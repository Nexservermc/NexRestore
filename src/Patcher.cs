using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Resources;
using Microsoft.Win32;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace NexRestore {
 /// <summary>单个补丁点在目标文件中的状态。</summary>
 public enum PatchState {
  /// <summary>尚未修改，需要处理。</summary>
  Pending,
  /// <summary>已经是期望的样子。</summary>
  Applied,
  /// <summary>此版本没有这个补丁点。</summary>
  NotFound
 }

 public sealed class PatchInfo {
  public string ToolVersion = AppVersion.Name;
  public int PatchRevision = 3;
  public string OriginalSha256;
  public string PatchedSha256;
  public string FileName;
  public string CreatedUtc;
 }

 public sealed class PatchReport {
  public string Title;
  public bool Required;
  public PatchState State;
 }

 sealed class EmbeddedResolver : DefaultAssemblyResolver {
  public ModuleDefinition Owner;
  readonly Dictionary<string, AssemblyDefinition> cache = new Dictionary<string, AssemblyDefinition>();
  public override AssemblyDefinition Resolve(AssemblyNameReference name) { return Resolve(name, new ReaderParameters()); }
  public override AssemblyDefinition Resolve(AssemblyNameReference name, ReaderParameters parameters) {
   AssemblyDefinition found;
   if (cache.TryGetValue(name.FullName, out found)) return found;
   if (Owner != null) foreach (var resource in Owner.Resources.OfType<EmbeddedResource>().Where(r => r.Name.EndsWith(".resources", StringComparison.Ordinal))) {
    using (var reader = new ResourceReader(resource.GetResourceStream())) {
     string type; byte[] data;
     try { reader.GetResourceData(name.Name, out type, out data); } catch (ArgumentException) { continue; }
     if (type != "ResourceTypeCode.ByteArray" || data.Length < 4) continue;
     using (var raw = new MemoryStream(data)) using (var binary = new BinaryReader(raw)) {
      var length = binary.ReadInt32();
      var bytes = binary.ReadBytes(length);
      found = AssemblyDefinition.ReadAssembly(new MemoryStream(bytes), new ReaderParameters { AssemblyResolver = this, InMemory = true });
      cache.Add(name.FullName, found); return found;
     }
    }
   }
   return base.Resolve(name, parameters);
  }
 }

 /// <summary>
 /// PCL 正式版的补丁集。定位方式参考 Campfire（github.com/Xocio/Campfire）：
 /// 只按类型名 / 方法名 / 代码形状匹配，不依赖固定偏移或固定局部变量序号，
 /// 因此 2.99.0 与 2.99.1 这类小版本差异可以共用同一套逻辑；
  /// 任何一个必需补丁点找不到就整体放弃，绝不写出半成品文件。
 /// </summary>
 public static class Patcher {
  public const string Marker = "NexRestoreVersion";
  public const string RevisionField = "NexRestorePatchRevision";
  public const int Revision = 3;

  /// <summary>PCL 关闭下载功能时提示框里的固定文案。</summary>
  const string Restriction = "为遵守相关法律法规，PCL 暂时不再提供 MC 下载功能，非常抱歉 qwq……";
  /// <summary>停用自动更新时写进启动器的提示，同时作为「已停用」的识别标记。</summary>
  public const string UpdateBlockMessage = "NexRestore 已停用启动器自动更新。如需更新，请手动下载新版本后重新运行 NexRestore。";

  const string DevKeyGetter = "get_HasDeveloperKey";
  /// <summary>改写开发者密钥门禁后写入方法的栈中性标记，用来在自检时识别这种已处理形态。</summary>
  const string OpenMarker = "NexRestore:DevKeyOpen";
  const string SecretType = "PCL.ModSecret";
  const string ModpackType = "PCL.ModModpack";
  const string PickerFilter = "整合包文件|*.zip;*.mrpack;*.rar|所有文件|*.*";

  static void Report(Action<double> progress, double value) { if (progress != null) progress(value); }
  static void Require(bool ok, string message) { if (!ok) throw new InvalidDataException(message); }

  static T Retry<T>(Func<T> action) {
   for (int attempt = 0; ; attempt++) try { return action(); }
   catch (IOException e) { var code = e.HResult & 0xffff; if (attempt >= 20 || (code != 32 && code != 33)) throw; Thread.Sleep(100); }
  }

  public static string Hash(string path) { return Retry(() => { using (var h = SHA256.Create()) using (var s = File.OpenRead(path)) return BitConverter.ToString(h.ComputeHash(s)).Replace("-", "").ToLowerInvariant(); }); }

  static AssemblyDefinition Read(string path) {
   var resolver = new EmbeddedResolver();
   resolver.AddSearchDirectory(Path.GetDirectoryName(path));
   resolver.AddSearchDirectory(System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory());
   resolver.AddSearchDirectory(Path.Combine(System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory(), "WPF"));
   var assembly = AssemblyDefinition.ReadAssembly(new MemoryStream(Retry(() => File.ReadAllBytes(path))), new ReaderParameters { InMemory = true, ReadSymbols = false, AssemblyResolver = resolver });
   resolver.Owner = assembly.MainModule; return assembly;
  }

  // ───────────────────────────── IL 查询 ─────────────────────────────

  static TypeDefinition FindType(ModuleDefinition m, string name) {
   return m.Types.SingleOrDefault(x => x.Name == name || x.FullName == name);
  }

  static TypeDefinition Type(ModuleDefinition m, string name) {
   var t = FindType(m, name);
   if (t == null) throw new InvalidDataException("未找到 PCL 模块：" + name);
   return t;
  }

  static MethodDefinition FindMethod(TypeDefinition t, string name, int count) {
   if (t == null) return null;
   var f = t.Methods.SingleOrDefault(x => x.Name == name && x.Parameters.Count == count);
   return f != null && f.HasBody ? f : null;
  }

  static MethodDefinition Method(TypeDefinition t, string name, int count) {
   var f = FindMethod(t, name, count);
   if (f == null) throw new InvalidDataException("未找到 PCL 方法：" + name);
   return f;
  }

  static string Operand(Instruction i) { return i.Operand == null ? "" : i.Operand.ToString(); }

  /// <summary>是否调用了指定类型的指定方法。</summary>
  static bool IsCall(Instruction i, string typeName, string methodName) {
   if (i.OpCode != OpCodes.Call && i.OpCode != OpCodes.Callvirt) return false;
   var reference = i.Operand as MethodReference;
   return reference != null
    && reference.Name == methodName
    && reference.DeclaringType != null
    && (reference.DeclaringType.Name == typeName || reference.DeclaringType.FullName == typeName);
  }

  static bool IsLdstr(Instruction i, string text) { return i.OpCode == OpCodes.Ldstr && Equals(i.Operand, text); }

  /// <summary>加载「下载功能已关闭」提示文案（排除更新日志里的「删除：」条目）。</summary>
  static bool IsBlockMessage(Instruction i) {
   if (i.OpCode != OpCodes.Ldstr) return false;
   var text = i.Operand as string;
   return text != null && text.Contains("不再提供 MC 下载功能") && !text.StartsWith("删除：", StringComparison.Ordinal);
  }

  static bool IsDevKey(Instruction i) { return IsCall(i, SecretType, DevKeyGetter); }

  static bool HasDevKey(MethodDefinition f) { return f != null && f.Body != null && f.Body.Instructions.Any(IsDevKey); }

  /// <summary>方法是否已被本工具改成「门禁恒开」形态。</summary>
  static bool IsOpened(MethodDefinition f) { return f != null && f.Body != null && f.Body.Instructions.Any(i => IsLdstr(i, OpenMarker)); }

  /// <summary>把方法内的开发者密钥判断改成恒为真（PCL 2.99.1 的下载入口用它做门禁）。</summary>
  static void OpenDevKey(MethodDefinition f) {
   var count = 0;
   foreach (var i in f.Body.Instructions) {
    if (!IsDevKey(i)) continue;
    i.OpCode = OpCodes.Ldc_I4_1;
    i.Operand = null;
    count++;
   }
   Require(count > 0, "未找到开发者密钥判断");
   // 2.99.1.1 里门禁后面本来就是完整的安装逻辑，所以只需开门禁、不做结构改写。
   // 但门禁一开，旧的状态识别条件（拦截文案 / Save_Click）就都不成立了，
   // 必须留一个明确的标记，否则写后自检会把自己的成果判成「待处理」。
   if (!IsOpened(f)) Prepend(f.Body, new[] { Instruction.Create(OpCodes.Ldstr, OpenMarker), Instruction.Create(OpCodes.Pop) });
  }

  static bool IsLdsfld(Instruction i, string typeName, string fieldName) {
   if (i.OpCode != OpCodes.Ldsfld) return false;
   var field = i.Operand as FieldReference;
   return field != null && field.Name == fieldName && field.DeclaringType != null
    && (field.DeclaringType.Name == typeName || field.DeclaringType.FullName == typeName);
  }

  static int IndexOf(IList<Instruction> list, Func<Instruction, bool> match, int start) {
   for (var i = start; i < list.Count; i++) if (match(list[i])) return i;
   return -1;
  }

  static int RequireIndex(IList<Instruction> list, Func<Instruction, bool> match, string description, int start) {
   var index = IndexOf(list, match, start);
   if (index < 0) throw new InvalidDataException("补丁点不匹配：" + description);
   return index;
  }

  static bool CallsMethod(MethodDefinition method, MethodDefinition callee) {
   if (method == null || !method.HasBody) return false;
   foreach (var i in method.Body.Instructions) {
    if (i.OpCode != OpCodes.Call) continue;
    var reference = i.Operand as MethodReference;
    if (reference == null || reference.Name != callee.Name) continue;
    if (reference.DeclaringType == null || reference.DeclaringType.Name != callee.DeclaringType.Name) continue;
    if (reference.Parameters.Count != callee.Parameters.Count) continue;
    return true;
   }
   return false;
  }

  // ───────────────────────────── IL 编辑 ─────────────────────────────

  /// <summary>把 [start, end] 区间换成 replacement。复用区间首条指令对象，并拒绝会破坏跳转/异常处理边界的替换。</summary>
  static void ReplaceRange(Mono.Cecil.Cil.MethodBody body, int start, int end, Instruction[] replacement) {
   var list = body.Instructions;
   Require(start >= 0 && end >= start && end < list.Count && replacement.Length > 0, "补丁区间无效");
   var removed = new HashSet<Instruction>();
   for (var i = start + 1; i <= end; i++) removed.Add(list[i]);

   for (var i = 0; i < list.Count; i++) {
    if (i >= start && i <= end) continue;
    var target = list[i].Operand as Instruction;
    if (target != null && removed.Contains(target)) throw new InvalidDataException("补丁点被外部跳转引用，拒绝修改");
    var many = list[i].Operand as Instruction[];
    if (many != null && many.Any(removed.Contains)) throw new InvalidDataException("补丁点被外部跳转引用，拒绝修改");
   }
   foreach (var handler in body.ExceptionHandlers) {
    if (removed.Contains(handler.TryStart)
     || (handler.TryEnd != null && removed.Contains(handler.TryEnd))
     || (handler.HandlerStart != null && removed.Contains(handler.HandlerStart))
     || (handler.HandlerEnd != null && removed.Contains(handler.HandlerEnd))
     || (handler.FilterStart != null && removed.Contains(handler.FilterStart)))
     throw new InvalidDataException("补丁点落在异常处理边界上，拒绝修改");
   }

   var head = list[start];
   head.OpCode = replacement[0].OpCode;
   head.Operand = replacement[0].Operand;
   for (var i = end; i > start; i--) list.RemoveAt(i);
   for (var i = 1; i < replacement.Length; i++) list.Insert(start + i, replacement[i]);
  }

  static void Prepend(Mono.Cecil.Cil.MethodBody body, IList<Instruction> instructions) {
   for (var i = 0; i < instructions.Count; i++) body.Instructions.Insert(i, instructions[i]);
  }

  static void LongBranches(MethodDefinition m) {
   foreach (var i in m.Body.Instructions) {
    if (i.OpCode == OpCodes.Br_S) i.OpCode = OpCodes.Br;
    else if (i.OpCode == OpCodes.Brtrue_S) i.OpCode = OpCodes.Brtrue;
    else if (i.OpCode == OpCodes.Brfalse_S) i.OpCode = OpCodes.Brfalse;
    else if (i.OpCode == OpCodes.Beq_S) i.OpCode = OpCodes.Beq;
    else if (i.OpCode == OpCodes.Bne_Un_S) i.OpCode = OpCodes.Bne_Un;
    else if (i.OpCode == OpCodes.Bge_S) i.OpCode = OpCodes.Bge;
    else if (i.OpCode == OpCodes.Bge_Un_S) i.OpCode = OpCodes.Bge_Un;
    else if (i.OpCode == OpCodes.Bgt_S) i.OpCode = OpCodes.Bgt;
    else if (i.OpCode == OpCodes.Bgt_Un_S) i.OpCode = OpCodes.Bgt_Un;
    else if (i.OpCode == OpCodes.Ble_S) i.OpCode = OpCodes.Ble;
    else if (i.OpCode == OpCodes.Ble_Un_S) i.OpCode = OpCodes.Ble_Un;
    else if (i.OpCode == OpCodes.Blt_S) i.OpCode = OpCodes.Blt;
    else if (i.OpCode == OpCodes.Blt_Un_S) i.OpCode = OpCodes.Blt_Un;
    else if (i.OpCode == OpCodes.Leave_S) i.OpCode = OpCodes.Leave;
   }
  }

  // ───────────────────────────── 补丁 1：下载页「安装」入口 ─────────────────────────────

  static MethodDefinition FindDownloadEntry(ModuleDefinition m) { return FindMethod(FindType(m, "PageDownloadLeft"), ".ctor", 0); }

  static PatchState StateDownloadEntry(ModuleDefinition m, MethodDefinition f) {
   var list = f.Body.Instructions;
   if (list.Any(i => Operand(i).Contains("ItemInstall"))) return PatchState.Pending;
   // 已处理：构造函数只剩 InitializeComponent + ret
   var init = IndexOf(list, i => IsCall(i, "PageDownloadLeft", "InitializeComponent"), 0);
   if (init >= 0 && init == list.Count - 2 && list[list.Count - 1].OpCode == OpCodes.Ret) return PatchState.Applied;
   return PatchState.NotFound;
  }

  static void ApplyDownloadEntry(ModuleDefinition m, MethodDefinition f) {
   var list = f.Body.Instructions;
   var init = RequireIndex(list, i => IsCall(i, "PageDownloadLeft", "InitializeComponent"), "下载页 InitializeComponent", 0);
   Require(list[list.Count - 1].OpCode == OpCodes.Ret, "下载页构造函数结尾不匹配");
   // 砍掉 InitializeComponent 之后的「隐藏安装入口 / 跳到 Mod 子页」整段
   ReplaceRange(f.Body, init + 1, list.Count - 1, new[] { Instruction.Create(OpCodes.Ret) });
  }

  // ───────────────────────────── 补丁 2：Minecraft 版本列表 ─────────────────────────────

  static MethodDefinition FindVersionList(ModuleDefinition m) { return FindMethod(FindType(m, "PageDownloadInstall"), "LoaderInit", 0); }

  static PatchState StateVersionList(ModuleDefinition m, MethodDefinition f) {
   if (IsOpened(f)) return PatchState.Applied;
   if (HasDevKey(f)) return PatchState.Pending;
   var list = f.Body.Instructions;
   if (list.Any(i => IsLdsfld(i, "ModDownload", "DlClientListLoader"))) return PatchState.Applied;
   if (list.Any(i => IsLdstr(i, "关闭下载"))) return PatchState.Pending;
   return PatchState.NotFound;
  }

  static void ApplyVersionList(ModuleDefinition m, MethodDefinition f) {
   if (HasDevKey(f)) { OpenDevKey(f); return; }
   var list = f.Body.Instructions;
   var start = RequireIndex(list, i => IsLdstr(i, "关闭下载"), "占位加载器名称", 0);
   var end = RequireIndex(list, delegate(Instruction i) {
    if (i.OpCode != OpCodes.Newobj) return false;
    var reference = i.Operand as MethodReference;
    return reference != null && reference.DeclaringType != null
     && reference.DeclaringType.FullName.StartsWith("PCL.ModLoader/LoaderTask`2", StringComparison.Ordinal);
   }, "占位加载器构造", start);

   var field = Type(m, "ModDownload").Fields.SingleOrDefault(x => x.Name == "DlClientListLoader");
   Require(field != null, "未找到版本列表加载器字段");
   ReplaceRange(f.Body, start, end, new[] { Instruction.Create(OpCodes.Ldsfld, field) });
  }

  // ───────────────────────────── 补丁 3：手动安装整合包 ─────────────────────────────

  static MethodDefinition FindModpackPicker(ModuleDefinition m) { return FindMethod(FindType(m, ModpackType), "ModpackInstall", 0); }

  static PatchState StateModpackPicker(ModuleDefinition m, MethodDefinition f) {
   if (IsOpened(f)) return PatchState.Applied;
   if (HasDevKey(f)) return PatchState.Pending;
   var list = f.Body.Instructions;
   // 我们重建后的标志：文件对话框用自己写的筛选串
   if (list.Any(i => IsLdstr(i, PickerFilter))) return PatchState.Applied;
   if (list.Any(IsBlockMessage)) return PatchState.Pending;
   return PatchState.NotFound;
  }

  static void ApplyModpackPicker(ModuleDefinition m, MethodDefinition f) {
   if (HasDevKey(f)) { OpenDevKey(f); return; }

   var type = Type(m, ModpackType);
   var installFromFile = Method(type, "ModpackInstall", 3);

   // 闭包：带 $VB$Local_File 字段、且其中某个方法会调用 ModpackInstall(file, instance, logo)
   var closure = type.NestedTypes.FirstOrDefault(x =>
    x.Fields.Any(y => y.Name == "$VB$Local_File") && x.Methods.Any(y => CallsMethod(y, installFromFile)));
   Require(closure != null, "未找到整合包安装闭包");
   var ctor = closure.Methods.FirstOrDefault(x => x.IsConstructor && !x.IsStatic && x.Parameters.Count == 0);
   Require(ctor != null, "整合包安装闭包缺少构造函数");
   var fileField = closure.Fields.First(x => x.Name == "$VB$Local_File");
   var lambda = closure.Methods.First(x => CallsMethod(x, installFromFile));

   f.Body.ExceptionHandlers.Clear();
   f.Body.Instructions.Clear();
   f.Body.Variables.Clear();
   f.Body.InitLocals = true;

   var local = new VariableDefinition(closure);
   f.Body.Variables.Add(local);
   var dialog = new VariableDefinition(m.ImportReference(typeof(OpenFileDialog)));
   f.Body.Variables.Add(dialog);

   var il = f.Body.GetILProcessor();
   var done = Instruction.Create(OpCodes.Ret);
   il.Emit(OpCodes.Newobj, ctor); il.Emit(OpCodes.Stloc, local);
   il.Emit(OpCodes.Newobj, m.ImportReference(typeof(OpenFileDialog).GetConstructor(System.Type.EmptyTypes))); il.Emit(OpCodes.Stloc, dialog);
   il.Emit(OpCodes.Ldloc, dialog);
   il.Emit(OpCodes.Ldstr, PickerFilter);
   il.Emit(OpCodes.Callvirt, m.ImportReference(typeof(FileDialog).GetProperty("Filter").GetSetMethod()));
   il.Emit(OpCodes.Ldloc, dialog);
   il.Emit(OpCodes.Callvirt, m.ImportReference(typeof(CommonDialog).GetMethod("ShowDialog", System.Type.EmptyTypes)));
   il.Emit(OpCodes.Pop);
   il.Emit(OpCodes.Ldloc, dialog);
   il.Emit(OpCodes.Callvirt, m.ImportReference(typeof(FileDialog).GetProperty("FileName").GetGetMethod()));
   il.Emit(OpCodes.Call, m.ImportReference(typeof(string).GetMethod("IsNullOrEmpty")));
   il.Emit(OpCodes.Brtrue, done);
   il.Emit(OpCodes.Ldloc, local);
   il.Emit(OpCodes.Ldloc, dialog);
   il.Emit(OpCodes.Callvirt, m.ImportReference(typeof(FileDialog).GetProperty("FileName").GetGetMethod()));
   il.Emit(OpCodes.Stfld, fileField);
   il.Emit(OpCodes.Ldloc, local);
   il.Emit(OpCodes.Ldftn, lambda);
   il.Emit(OpCodes.Newobj, m.ImportReference(typeof(ThreadStart).GetConstructor(new[] { typeof(object), typeof(IntPtr) })));
   il.Emit(OpCodes.Newobj, m.ImportReference(typeof(Thread).GetConstructor(new[] { typeof(ThreadStart) })));
   il.Emit(OpCodes.Dup);
   il.Emit(OpCodes.Ldc_I4_1);
   il.Emit(OpCodes.Callvirt, m.ImportReference(typeof(Thread).GetProperty("IsBackground").GetSetMethod()));
   il.Emit(OpCodes.Callvirt, m.ImportReference(typeof(Thread).GetMethod("Start", System.Type.EmptyTypes)));
   il.Append(done);
  }

  // ───────────────────────────── 补丁 4：整合包格式分派 ─────────────────────────────

  static MethodDefinition FindModpackDispatch(ModuleDefinition m) { return FindMethod(FindType(m, ModpackType), "ModpackInstall", 3); }

  static PatchState StateModpackDispatch(ModuleDefinition m, MethodDefinition f) {
   if (IsOpened(f)) return PatchState.Applied;
   if (HasDevKey(f)) return PatchState.Pending;
   var list = f.Body.Instructions;
   if (list.Any(i => IsCall(i, ModpackType, "InstallPackCompress"))) return PatchState.Applied;
   if (list.Any(IsBlockMessage)) return PatchState.Pending;
   return PatchState.NotFound;
  }

  /// <summary>取出 stloc 系指令写入的局部变量；stloc.0~3 是无操作数的宏指令，必须单独处理。</summary>
  static VariableDefinition StoredLocal(Mono.Cecil.Cil.MethodBody body, Instruction i) {
   if (i.OpCode == OpCodes.Stloc_0) return body.Variables.Count > 0 ? body.Variables[0] : null;
   if (i.OpCode == OpCodes.Stloc_1) return body.Variables.Count > 1 ? body.Variables[1] : null;
   if (i.OpCode == OpCodes.Stloc_2) return body.Variables.Count > 2 ? body.Variables[2] : null;
   if (i.OpCode == OpCodes.Stloc_3) return body.Variables.Count > 3 ? body.Variables[3] : null;
   if (i.OpCode == OpCodes.Stloc || i.OpCode == OpCodes.Stloc_S) return i.Operand as VariableDefinition;
   return null;
  }

  static bool IsMinusOne(Instruction i) {
   return i.OpCode == OpCodes.Ldc_I4_M1 || (i.OpCode == OpCodes.Ldc_I4 && Equals(i.Operand, -1));
  }

  static void ApplyModpackDispatch(ModuleDefinition m, MethodDefinition f) {
   if (HasDevKey(f)) { OpenDevKey(f); return; }

   var type = Type(m, ModpackType);
   var list = f.Body.Instructions;
   var denied = list[RequireIndex(list, IsBlockMessage, "整合包限制入口", 0)];
   Require(denied.Next != null && denied.Next.OpCode == OpCodes.Newobj && denied.Next.Next != null && denied.Next.Next.OpCode == OpCodes.Throw,
    "整合包限制结构不匹配");

   // 局部变量按类型/赋值特征定位，不依赖固定序号（小版本之间可能挪位）
   VariableDefinition archive = null, baseFolder = null, kind = null;
   foreach (var v in f.Body.Variables) {
    if (archive == null && v.VariableType.FullName == "System.IO.Compression.ZipArchive") archive = v;
   }
   for (var i = 0; i + 1 < list.Count; i++) {
    var store = StoredLocal(f.Body, list[i + 1]);
    if (store == null) continue;
    if (kind == null && IsMinusOne(list[i])) kind = store;
    if (baseFolder == null && IsLdstr(list[i], "")) baseFolder = store;
   }
   Require(archive != null && baseFolder != null && kind != null, "整合包局部变量不匹配");

   var handler = f.Body.ExceptionHandlers.FirstOrDefault(e => e.HandlerType == ExceptionHandlerType.Finally
    && e.TryStart != null && e.TryStart.Offset < denied.Offset
    && e.HandlerStart != null && e.HandlerStart.Offset > denied.Offset);
   Require(handler != null && handler.HandlerEnd == null, "整合包清理结构不匹配");

   var result = new VariableDefinition(f.ReturnType);
   f.Body.Variables.Add(result);
   f.Body.InitLocals = true;

   var exit = Instruction.Create(OpCodes.Ldloc, result);
   var fallback = Instruction.Create(OpCodes.Nop);
   var targets = new Instruction[10];
   for (var i = 0; i < targets.Length; i++) targets[i] = Instruction.Create(OpCodes.Nop);

   var code = new List<Instruction>();
   code.Add(Instruction.Create(OpCodes.Ldloc, kind));
   code.Add(Instruction.Create(OpCodes.Switch, targets));
   code.Add(Instruction.Create(OpCodes.Br, fallback));

   var names = new Dictionary<int, string> {
    { 0, "InstallPackCurseForge" }, { 1, "InstallPackHMCL" }, { 2, "InstallPackMMC" },
    { 3, "InstallPackMCBBS" }, { 4, "InstallPackModrinth" }, { 9, "InstallPackLauncherPack" }
   };
   for (var n = 0; n < 10; n++) {
    code.Add(targets[n]);
    string name;
    if (!names.TryGetValue(n, out name)) { code.Add(Instruction.Create(OpCodes.Br, fallback)); continue; }
    var call = type.Methods.SingleOrDefault(x => x.Name == name);
    Require(call != null, "未找到整合包安装方法：" + name);
    // 安装方法共用参数前缀 (file, archive, baseFolder, instanceName, logo)
    code.Add(Instruction.Create(OpCodes.Ldarg_0));
    code.Add(Instruction.Create(OpCodes.Ldloc, archive));
    code.Add(Instruction.Create(OpCodes.Ldloc, baseFolder));
    if (call.Parameters.Count >= 4) code.Add(Instruction.Create(OpCodes.Ldarg_1));
    if (call.Parameters.Count >= 5) code.Add(Instruction.Create(OpCodes.Ldarg_2));
    code.Add(Instruction.Create(OpCodes.Call, call));
    code.Add(Instruction.Create(OpCodes.Stloc, result));
    code.Add(Instruction.Create(OpCodes.Leave, exit));
   }
   code.Add(fallback);
   code.Add(Instruction.Create(OpCodes.Ldarg_0));
   code.Add(Instruction.Create(OpCodes.Ldloc, archive));
   code.Add(Instruction.Create(OpCodes.Call, type.Methods.Single(x => x.Name == "InstallPackCompress")));
   code.Add(Instruction.Create(OpCodes.Stloc, result));
   code.Add(Instruction.Create(OpCodes.Leave, exit));

   // throw 的三条指令整体替换成跳转 + 分派表，仍然留在原来的 try/finally 里
   ReplaceRange(f.Body, list.IndexOf(denied), list.IndexOf(denied) + 2, code.ToArray());
   var il = f.Body.GetILProcessor();
   il.Append(exit);
   il.Append(Instruction.Create(OpCodes.Ret));
   handler.HandlerEnd = exit;
   LongBranches(f);
  }

  // ───────────────────────────── 补丁 5：在线整合包「安装」按钮 ─────────────────────────────

  static MethodDefinition FindModpackDetail(ModuleDefinition m) {
   return FindMethod(FindType(m, "PageDownloadResourceDetail"), "InitializeStackResourceVersions", 1);
  }

  static PatchState StateModpackDetail(ModuleDefinition m, MethodDefinition f) {
   if (IsOpened(f)) return PatchState.Applied;
   var type = FindType(m, "PageDownloadResourceDetail");
   if (type != null && type.Methods.Any(x => x.Name == "NexRestorePrimaryClick")) return PatchState.Applied;
   if (HasDevKey(f)) return PatchState.Pending;
   if (f.Body.Instructions.Any(i => i.OpCode == OpCodes.Ldftn && Operand(i).Contains("::Save_Click("))) return PatchState.Pending;
   return PatchState.NotFound;
  }

  static void ApplyModpackDetail(ModuleDefinition m, MethodDefinition f) {
   if (HasDevKey(f)) { OpenDevKey(f); return; }

   var type = Type(m, "PageDownloadResourceDetail");
   var list = f.Body.Instructions;
   var call = list.FirstOrDefault(i => i.OpCode == OpCodes.Ldftn && Operand(i).Contains("::Save_Click("));
   Require(call != null && call.Next != null && call.Next.OpCode == OpCodes.Newobj && call.Next.Next != null && call.Next.Next.OpCode == OpCodes.Ldnull,
    "在线整合包入口不匹配");

   // 把「主按钮 = 保存」换成：整合包类型走安装，其余仍走保存
   var primary = Type(m, "MyListItem").NestedTypes.Single(x => x.Name == "ClickEventHandler");
   var wrapper = new MethodDefinition("NexRestorePrimaryClick", Mono.Cecil.MethodAttributes.Private, m.TypeSystem.Void);
   foreach (var p in primary.Methods.Single(x => x.Name == "Invoke").Parameters) wrapper.Parameters.Add(new ParameterDefinition(p.ParameterType));
   type.Methods.Add(wrapper);
   var il = wrapper.Body.GetILProcessor();
   var save = Instruction.Create(OpCodes.Ldarg_0);
   il.Emit(OpCodes.Ldarg_0);
   il.Emit(OpCodes.Ldfld, type.Fields.Single(x => x.Name == "TargetResourceType"));
   il.Emit(OpCodes.Ldc_I4_2);
   il.Emit(OpCodes.Bne_Un, save);
   il.Emit(OpCodes.Ldarg_0);
   il.Emit(OpCodes.Ldarg_1);
   il.Emit(OpCodes.Castclass, Type(m, "MyListItem"));
   il.Emit(OpCodes.Ldarg_2);
   il.Emit(OpCodes.Call, Method(type, "Install_Click", 2));
   il.Emit(OpCodes.Ret);
   il.Append(save);
   il.Emit(OpCodes.Ldarg_1);
   il.Emit(OpCodes.Ldarg_2);
   il.Emit(OpCodes.Call, Method(type, "Save_Click", 2));
   il.Emit(OpCodes.Ret);
   call.Operand = wrapper;

   // 副按钮（保存图标）在整合包类型下不再挂事件，避免和主按钮重复
   var second = Type(m, "MyIconButton").NestedTypes.Single(x => x.Name == "ClickEventHandler");
   var nullarg = call.Next.Next;
   var ready = Instruction.Create(OpCodes.Nop);
   var absent = Instruction.Create(OpCodes.Ldnull);
   var injected = new[] {
    Instruction.Create(OpCodes.Ldarg_0), Instruction.Create(OpCodes.Ldfld, type.Fields.Single(x => x.Name == "TargetResourceType")),
    Instruction.Create(OpCodes.Ldc_I4_2), Instruction.Create(OpCodes.Bne_Un, absent),
    Instruction.Create(OpCodes.Ldarg_0), Instruction.Create(OpCodes.Ldftn, Method(type, "Save_Click", 2)),
    Instruction.Create(OpCodes.Newobj, second.Methods.Single(x => x.IsConstructor)), Instruction.Create(OpCodes.Br, ready),
    absent, ready
   };
   nullarg.OpCode = OpCodes.Nop; nullarg.Operand = null;
   var proc = f.Body.GetILProcessor();
   var cursor = nullarg;
   foreach (var i in injected) { proc.InsertAfter(cursor, i); cursor = i; }
   LongBranches(f);
  }

  // ───────────────────────────── 补丁 6：修改版本页的 Minecraft 卡片 ─────────────────────────────

  static MethodDefinition FindModifyVersion(ModuleDefinition m) { return FindMethod(FindType(m, "PageDownloadModify"), "LoadInstanceFinished", 1); }

  static bool TryVisibilityValue(IList<Instruction> list, out int start, out int end) {
   start = end = -1;
   var card = IndexOf(list, i => IsCall(i, "PageDownloadInstall", "get_CardMinecraft"), 0);
   if (card < 0) return false;
   var setter = IndexOf(list, i => IsCall(i, "UIElement", "set_Visibility"), card + 1);
   if (setter < card + 2) return false;
   start = card + 1;
   end = setter - 1;
   return true;
  }

  static PatchState StateModifyVersion(ModuleDefinition m, MethodDefinition f) {
   int start, end;
   if (!TryVisibilityValue(f.Body.Instructions, out start, out end)) return PatchState.NotFound;
   for (var i = start; i <= end; i++) if (IsDevKey(f.Body.Instructions[i])) return PatchState.Pending;
   var value = f.Body.Instructions[start];
   var visible = start == end && value.OpCode == OpCodes.Ldc_I4_0;
   return visible ? PatchState.Applied : PatchState.Pending;
  }

  static void ApplyModifyVersion(ModuleDefinition m, MethodDefinition f) {
   int start, end;
   Require(TryVisibilityValue(f.Body.Instructions, out start, out end), "未找到 Minecraft 卡片可见性赋值");
   // Visibility.Visible = 0
   ReplaceRange(f.Body, start, end, new[] { Instruction.Create(OpCodes.Ldc_I4_0) });
  }

  // ───────────────────────────── 补丁 7：停用自动更新 ─────────────────────────────

  static MethodDefinition FindUpdateStart(ModuleDefinition m) {
   var type = FindType(m, SecretType);
   if (type == null) return null;
   foreach (var count in new[] { 2, 1 }) {
    var f = FindMethod(type, "UpdateStart", count);
    if (f != null && f.Parameters.Count > 0 && f.Parameters[0].ParameterType.FullName == "System.Boolean") return f;
   }
   return null;
  }

  static PatchState StateUpdateBlock(ModuleDefinition m, MethodDefinition f) {
   return f.Body.Instructions.Any(i => IsLdstr(i, UpdateBlockMessage)) ? PatchState.Applied : PatchState.Pending;
  }

  static void ApplyUpdateBlock(ModuleDefinition m, MethodDefinition f) {
   var hint = FindMethod(FindType(m, "ModMain"), "Hint", 3);
   Require(hint != null, "未找到启动器提示方法");
   var ret = Instruction.Create(OpCodes.Ret);
   // 非静默更新时给一句提示，然后直接返回，不再下载/替换自身
   Prepend(f.Body, new[] {
    Instruction.Create(OpCodes.Ldarg, f.Parameters[0]),
    Instruction.Create(OpCodes.Brtrue, ret),
    Instruction.Create(OpCodes.Ldstr, UpdateBlockMessage),
    Instruction.Create(OpCodes.Ldc_I4_0),
    Instruction.Create(OpCodes.Ldc_I4_1),
    Instruction.Create(OpCodes.Call, hint),
    ret
   });
  }

  // ───────────────────────────── 补丁表 ─────────────────────────────

  sealed class Spec {
   public readonly string Title;
   public readonly bool Required;
   public readonly Func<ModuleDefinition, MethodDefinition> Find;
   public readonly Func<ModuleDefinition, MethodDefinition, PatchState> State;
   public readonly Action<ModuleDefinition, MethodDefinition> Apply;

   public Spec(string title, bool required, Func<ModuleDefinition, MethodDefinition> find, Func<ModuleDefinition, MethodDefinition, PatchState> state, Action<ModuleDefinition, MethodDefinition> apply) {
    Title = title;
    Required = required;
    Find = find;
    State = state;
    Apply = apply;
   }
  }

  static readonly Spec[] Specs = {
   new Spec("下载页入口", false, FindDownloadEntry, StateDownloadEntry, ApplyDownloadEntry),
   new Spec("Minecraft 版本列表", true, FindVersionList, StateVersionList, ApplyVersionList),
   new Spec("手动安装整合包", true, FindModpackPicker, StateModpackPicker, ApplyModpackPicker),
   new Spec("整合包格式分派", true, FindModpackDispatch, StateModpackDispatch, ApplyModpackDispatch),
   new Spec("在线整合包安装", false, FindModpackDetail, StateModpackDetail, ApplyModpackDetail),
   new Spec("修改版本页", false, FindModifyVersion, StateModifyVersion, ApplyModifyVersion),
   new Spec("停用自动更新", false, FindUpdateStart, StateUpdateBlock, ApplyUpdateBlock)
  };

  static List<PatchReport> Evaluate(ModuleDefinition m) {
   var reports = new List<PatchReport>();
   foreach (var spec in Specs) {
    var report = new PatchReport { Title = spec.Title, Required = spec.Required, State = PatchState.NotFound };
    try {
     var target = spec.Find(m);
     if (target != null) report.State = spec.State(m, target);
    } catch (Exception) {
     report.State = PatchState.NotFound;
    }
    reports.Add(report);
   }
   return reports;
  }

  static string Describe(PatchState state) {
   switch (state) {
    case PatchState.Pending: return "待处理";
    case PatchState.Applied: return "正常";
    default: return "此版本无此项";
   }
  }

  static bool Supported(Version version) {
   // 只认 2.99.x：定位逻辑按代码形状匹配，同系列小版本可共用；结构不符会在校验阶段整体放弃。
   return version != null && version.Major == 2 && version.Minor == 99;
  }

  static FieldDefinition MarkerField(ModuleDefinition m) {
   var type = FindType(m, SecretType);
   if (type == null) return null;
   return type.Fields.SingleOrDefault(f => f.Name == Marker);
  }

  // ───────────────────────────── 公共入口 ─────────────────────────────

  /// <summary>只读诊断：打印指定类型的字段与方法 IL，便于比对不同 PCL 小版本的结构差异。</summary>
  public static string Dump(string path, string typeName, string methodName, int parameterCount) {
   var text = new StringBuilder();
   using (var a = Read(path)) {
    var m = a.MainModule;
    var types = new List<TypeDefinition>();
    foreach (var t in m.Types) { types.Add(t); foreach (var n in t.NestedTypes) types.Add(n); }
    var hit = types.Where(t => t.Name == typeName || t.FullName == typeName).ToList();
    if (hit.Count == 0) return "未找到类型：" + typeName + "\r\n可用类型：" + string.Join(", ", types.Select(t => t.Name).Take(80).ToArray());
    text.AppendLine("assembly " + a.Name.FullName);
    foreach (var t in hit) {
     text.AppendLine("type " + t.FullName + " (fields=" + t.Fields.Count + ", methods=" + t.Methods.Count + ")");
     foreach (var f in t.Fields) text.AppendLine("  field " + f.Name + " : " + f.FieldType + (f.IsLiteral ? " = " + (f.Constant == null ? "null" : f.Constant.ToString()) : ""));
     foreach (var md in t.Methods.Where(x => x.Name == methodName && (parameterCount < 0 || x.Parameters.Count == parameterCount))) {
      text.AppendLine("  method " + md.Name + "(" + string.Join(", ", md.Parameters.Select(p => p.ParameterType.Name).ToArray()) + ")");
      if (!md.HasBody) continue;
      text.AppendLine("    locals: " + string.Join(", ", md.Body.Variables.Select(v => v.VariableType.Name).ToArray()));
      foreach (var i in md.Body.Instructions) text.AppendLine("    " + i);
      foreach (var eh in md.Body.ExceptionHandlers) text.AppendLine("    EH " + eh.HandlerType + " try@" + eh.TryStart.Offset + " handler@" + (eh.HandlerStart == null ? -1 : eh.HandlerStart.Offset) + " end@" + (eh.HandlerEnd == null ? -1 : eh.HandlerEnd.Offset));
     }
    }
   }
   return text.ToString();
  }

  public static string Inspect(string path, Action<double> progress = null) {
   using (var a = Read(path)) {
    Report(progress, 0.5);
    var m = a.MainModule;
    var version = a.Name.Version;
    var reports = Evaluate(m);
    var patched = MarkerField(m) != null;
    var pending = reports.Count(r => r.State == PatchState.Pending);

    var head = "PCL " + version;
    if (!Supported(version)) head += "（未适配的版本）";
    var summary = patched ? "已恢复下载功能，并已停用启动器自动更新"
     : pending > 0 ? "下载功能受限，可以恢复"
     : "下载功能正常，无需恢复";

    var text = new StringBuilder();
    text.AppendLine(head);
    text.AppendLine(summary);
    foreach (var report in reports) text.AppendLine("· " + report.Title + "：" + Describe(report.State));
    text.AppendLine("SHA256: " + Hash(path));
    Report(progress, 1.0);
    return text.ToString().TrimEnd();
   }
  }

  static void EnsureNotRunning(string path) {
   foreach (var process in System.Diagnostics.Process.GetProcessesByName(Path.GetFileNameWithoutExtension(path))) using (process) {
    string running = null;
    try { running = process.MainModule.FileName; } catch (System.ComponentModel.Win32Exception) { }
    if (string.Equals(running, path, StringComparison.OrdinalIgnoreCase)) throw new IOException("请先退出选中的 PCL，再执行操作。");
   }
  }

  static void Replace(string source, string destination) {
   for (int attempt = 0; ; attempt++) try { File.Replace(source, destination, null); return; }
   catch (IOException e) { var code = e.HResult & 0xffff; if (attempt >= 20 || (code != 32 && code != 33)) throw; Thread.Sleep(100); }
  }

  public static string Enable(string path, Action<double> progress = null) {
   path = Path.GetFullPath(path);
   EnsureNotRunning(path);
   Report(progress, 0.05);
   var originalHash = Hash(path);
   Report(progress, 0.12);
   var backup = path + ".nexrestore.bak";
   var record = path + ".nexrestore.json";
   var temp = path + ".nexrestore-" + Guid.NewGuid().ToString("N") + ".tmp";
   var applied = new List<string>();
   try {
    using (var a = Read(path)) {
     Report(progress, 0.22);
     var m = a.MainModule;
     Require(Supported(a.Name.Version), "当前仅支持 PCL 2.99.x（2.99.0 / 2.99.1），此文件版本为 " + a.Name.Version);

     var marker = MarkerField(m);
     if (marker != null) {
      var revision = FindType(m, SecretType).Fields.SingleOrDefault(f => f.Name == RevisionField);
      if (revision != null && Equals(revision.Constant, Revision)) {
       Report(progress, 1.0);
       return "此 PCL 已恢复，无需重复操作。";
      }
      // 旧版补丁：先按备份还原，再用当前规则重新打
      a.Dispose();
      Restore(path, progress);
      return Enable(path, progress);
     }

     Report(progress, 0.30);
     var before = Evaluate(m);
     var missing = before.Where(r => r.Required && r.State == PatchState.NotFound).ToList();
     Require(missing.Count == 0, "此 PCL 版本缺少必要的补丁点：" + string.Join("、", missing.Select(r => r.Title).ToArray()) + "。未做任何修改。");

     for (var i = 0; i < Specs.Length; i++) {
      var spec = Specs[i];
      var report = before[i];
      if (report.State != PatchState.Pending) continue;
      var target = spec.Find(m);
      Require(target != null, "补丁点已失效：" + spec.Title);
      spec.Apply(m, target);
      applied.Add(spec.Title);
      Report(progress, 0.30 + 0.45 * (i + 1) / Specs.Length);
     }

     // 打完之后自检：不能留下仍然待处理的项目
     var after = Evaluate(m);
     var stuck = after.Where(r => r.State == PatchState.Pending).ToList();
     Require(stuck.Count == 0, "补丁未全部生效：" + string.Join("、", stuck.Select(r => r.Title).ToArray()) + "。未做任何修改。");

     // 官方那个总开关也一并关掉，保证各入口一致
     var flag = FindType(m, SecretType).Fields.SingleOrDefault(f => f.Name == "RestrictMcDownload");
     if (flag != null && flag.IsLiteral && Equals(flag.Constant, true)) flag.Constant = false;

     var secret = Type(m, SecretType);
     secret.Fields.Add(new FieldDefinition(Marker, Mono.Cecil.FieldAttributes.Assembly | Mono.Cecil.FieldAttributes.Static | Mono.Cecil.FieldAttributes.Literal | Mono.Cecil.FieldAttributes.HasDefault, m.TypeSystem.String) { Constant = AppVersion.Name });
     secret.Fields.Add(new FieldDefinition(RevisionField, Mono.Cecil.FieldAttributes.Assembly | Mono.Cecil.FieldAttributes.Static | Mono.Cecil.FieldAttributes.Literal | Mono.Cecil.FieldAttributes.HasDefault, m.TypeSystem.Int32) { Constant = Revision });

     Report(progress, 0.78);
     a.Write(temp);
    }

    Report(progress, 0.86);
    using (var verified = Read(temp)) {
     Require(MarkerField(verified.MainModule) != null, "写入校验失败：未写入恢复标记");
     var states = Evaluate(verified.MainModule);
     var pending = states.Where(r => r.State == PatchState.Pending).ToList();
     Require(pending.Count == 0, "写入校验失败：" + string.Join("、", pending.Select(r => r.Title).ToArray()));
    }

    if (File.Exists(backup)) Require(Hash(backup) == originalHash, "已有不同原文件的备份，请先还原或选择新的 PCL 文件");
    else File.Copy(path, backup, false);

    Report(progress, 0.94);
    var info = new PatchInfo { OriginalSha256 = originalHash, PatchedSha256 = Hash(temp), FileName = Path.GetFileName(path), CreatedUtc = DateTime.UtcNow.ToString("o") };
    File.WriteAllText(record, new JavaScriptSerializer().Serialize(info));
    Replace(temp, path);
    Report(progress, 1.0);
    return "已恢复下载功能（" + string.Join("、", applied.ToArray()) + "）。"
     + (applied.Contains("停用自动更新") ? "\r\n注意：启动器自动更新已停用，升级请手动下载新版后重新运行 NexRestore。" : "")
     + "\r\n原文件备份：" + backup;
   } finally { if (File.Exists(temp)) File.Delete(temp); }
  }

  public static string Restore(string path, Action<double> progress = null) {
   path = Path.GetFullPath(path);
   EnsureNotRunning(path);
   var backup = path + ".nexrestore.bak";
   var record = path + ".nexrestore.json";
   Require(File.Exists(backup) && File.Exists(record), "未找到此文件的原始备份");
   var info = new JavaScriptSerializer().Deserialize<PatchInfo>(File.ReadAllText(record));
   Require(Hash(backup) == info.OriginalSha256, "备份校验失败");
   var current = Hash(path);
   if (current == info.OriginalSha256) { Report(progress, 1.0); return "此文件已经是原版。"; }
   Require(current == info.PatchedSha256, "PCL 文件在恢复下载后被其他程序修改，未覆盖");
   Report(progress, 0.6);
   var temp = path + ".nexrestore-restore-" + Guid.NewGuid().ToString("N") + ".tmp";
   try { File.Copy(backup, temp, false); Replace(temp, path); } finally { if (File.Exists(temp)) File.Delete(temp); }
   Report(progress, 1.0);
   return "已还原为操作前的 PCL，备份继续保留。";
  }
 }
}
