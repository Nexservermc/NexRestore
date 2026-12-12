using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using Mono.Cecil;

namespace NexRestore {
 /// <summary>
 /// PCL CE（.NET 单文件 bundle）区域限制绕过：把 PCL.Core.dll 里
 /// RegionAssessment.get_IsRestricted 的方法体改成 ldc.i4.0; ret，并把方法头 CodeSize 压到 2。
 /// 只改 3 个原始字节，不动任何元数据，因此 bundle 布局与后续方法 RVA 都不受影响。
 /// </summary>
 public static class CePatcher {
  public const string CoreName = "PCL.Core.dll";
  public const string BackupSuffix = ".nexrestore-ce.bak";
  public const string RecordSuffix = ".nexrestore-ce.json";

  const string TargetNamespace = "PCL.Core.App.Region";
  const string TargetTypeName = "RegionAssessment";
  const string TargetMethodName = "get_IsRestricted";

  // apphost 中的 32 字节 bundle 签名，紧邻其前的 8 字节是 bundle header 的文件偏移。
  static readonly byte[] BundleSignature = new byte[] {
   0x8b, 0x12, 0x02, 0xb9, 0x6a, 0x61, 0x20, 0x38,
   0x72, 0x7b, 0x93, 0x02, 0x14, 0xd7, 0xa0, 0x32,
   0x13, 0xf5, 0xb9, 0xe6, 0xef, 0xae, 0x33, 0x18,
   0xee, 0x3b, 0x2d, 0xce, 0x24, 0xb3, 0x6a, 0xae
  };

  sealed class CeRecord {
   public string OriginalSha256 { get; set; }
   public string PatchedSha256 { get; set; }
   public string Mode { get; set; }
   public string CreatedUtc { get; set; }
  }

  sealed class BundleEntry {
   public string Name;
   public long Offset;
   public long Size;
   public long CompressedSize;
   public byte Type;
  }

  sealed class BundleInfo {
   public uint Major;
   public uint Minor;
   public string BundleId;
   public List<BundleEntry> Entries;
  }

  sealed class MethodLocation {
   public int BodyOffset;
   public int CodeOffset;
   public int CodeSize;
   public bool Fat;
   public bool Patched;
  }

  /// <summary>粗判：文件是否为 .NET 单文件 bundle（含内嵌 PCL.Core.dll）。</summary>
  public static bool LooksLikeBundle(string path) {
   try {
    var info = new FileInfo(path);
    if (!info.Exists || info.Length < 2 * 1024 * 1024) return false;
    var bytes = File.ReadAllBytes(path);
    long header;
    return TryFindBundle(bytes, out header);
   } catch (IOException) { return false; } catch (UnauthorizedAccessException) { return false; }
  }

  public static bool IsPclCe(string path) {
   try {
    var bytes = File.ReadAllBytes(path);
    long header;
    if (!TryFindBundle(bytes, out header)) return false;
    var bundle = ReadBundle(bytes, header);
    return bundle.Entries.Any(entry => Base(entry.Name).Equals(CoreName, StringComparison.OrdinalIgnoreCase));
   } catch (Exception) { return false; }
  }

  const string MarkerPrefix = "PCLCE";

  public static string Inspect(string path, Action<double> progress = null) {
   var full = Path.GetFullPath(path);
   var payload = Load(full);
   var method = FindTargetMethod(payload.CoreBytes);
   var builder = new StringBuilder();
   builder.AppendLine("PCL CE 区域限制：" + payload.Description);
   builder.AppendLine("目标方法：" + TargetNamespace + "." + TargetTypeName + "::" + TargetMethodName + "（代码 " + method.CodeSize + " 字节，" + (method.Fat ? "fat" : "tiny") + " 头）");
   if (method.Patched) builder.Append("已绕过：中国大陆区域限制不会再拦截下载与安装。");
   else builder.Append("未绕过：可以执行「绕过区域限制」。");
   if (File.Exists(full + BackupSuffix)) builder.Append("\r\n原始备份：" + full + BackupSuffix);
   if (progress != null) progress(1.0);
   return builder.ToString();
  }

  /// <summary>调试用：输出目标方法在载荷中的位置信息。</summary>
  public static string Probe(string path) {
   var payload = Load(Path.GetFullPath(path));
   var method = FindTargetMethod(payload.CoreBytes);
   return "base=" + payload.CoreBase + " body=" + method.BodyOffset + " code=" + method.CodeOffset + " size=" + method.CodeSize + " fat=" + method.Fat + " patched=" + method.Patched;
  }

  public static string Enable(string path, Action<double> progress = null) {
   var full = Path.GetFullPath(path);
   EnsureNotRunning(full);
   if (progress != null) progress(0.1);
   var payload = Load(full);
   var method = FindTargetMethod(payload.CoreBytes);
   if (method.Patched) { if (progress != null) progress(1.0); return "此启动器已经绕过区域限制，无需重复操作。"; }

   var originalHash = Hash(payload.HostBytes);
   if (progress != null) progress(0.4);
   var backup = payload.HostPath + BackupSuffix;
   var recordPath = payload.HostPath + RecordSuffix;

   payload.HostBytes[payload.CoreBase + method.CodeOffset] = 0x16;      // ldc.i4.0
   payload.HostBytes[payload.CoreBase + method.CodeOffset + 1] = 0x2A;  // ret
   if (method.Fat) {
    var size = BitConverter.GetBytes(2);
    Array.Copy(size, 0, payload.HostBytes, payload.CoreBase + method.BodyOffset + 4, 4);
   } else {
    payload.HostBytes[payload.CoreBase + method.BodyOffset] = (byte)((2 << 2) | 2); // tiny 头：CodeSize 2
   }

   var temp = payload.HostPath + ".nexrestore-ce-" + Guid.NewGuid().ToString("N") + ".tmp";
   File.WriteAllBytes(temp, payload.HostBytes);
   var patchedHash = Hash(temp);
   if (progress != null) progress(0.7);

   if (!File.Exists(backup)) File.Copy(payload.HostPath, backup, false);
   var record = new CeRecord {
    OriginalSha256 = originalHash,
    PatchedSha256 = patchedHash,
    Mode = payload.Mode,
    CreatedUtc = DateTime.UtcNow.ToString("o")
   };
   File.WriteAllText(recordPath, new JavaScriptSerializer().Serialize(record));

   Replace(temp, payload.HostPath);
   if (progress != null) progress(1.0);
   return "已绕过区域限制。\r\n原文件备份：" + backup + "\r\n注意：启动器自更新会用官方文件覆盖，需要重新绕过。";
  }

  public static string Restore(string path, Action<double> progress = null) {
   var full = Path.GetFullPath(path);
   var hostPath = full;
   if (!Base(full).Equals(CoreName, StringComparison.OrdinalIgnoreCase)) {
    var sibling = Path.Combine(Path.GetDirectoryName(full), CoreName);
    if (!LooksLikeBundle(full) && File.Exists(sibling)) hostPath = sibling;
   }
   EnsureNotRunning(full);

   var backup = hostPath + BackupSuffix;
   var recordPath = hostPath + RecordSuffix;
   if (!File.Exists(backup) || !File.Exists(recordPath)) throw new InvalidDataException("没有找到此启动器的原始备份，无法还原。");

   var record = new JavaScriptSerializer().Deserialize<CeRecord>(File.ReadAllText(recordPath));
   if (Hash(backup) != record.OriginalSha256) throw new InvalidDataException("备份校验失败，未做任何修改。");
   var current = Hash(hostPath);
   if (current == record.OriginalSha256) { if (progress != null) progress(1.0); return "此文件已经是原版。"; }
   if (current != record.PatchedSha256) throw new InvalidDataException("文件在绕过之后被其他程序改过，未覆盖。");

   if (progress != null) progress(0.6);
   var temp = hostPath + ".nexrestore-ce-restore-" + Guid.NewGuid().ToString("N") + ".tmp";
   try {
    File.Copy(backup, temp, false);
    Replace(temp, hostPath);
   } finally {
    if (File.Exists(temp)) File.Delete(temp);
   }
   if (progress != null) progress(1.0);
   return "已还原为绕过前的原始文件，备份继续保留。";
  }

  // ───────────────────────────── 载荷定位 ─────────────────────────────

  sealed class Payload {
   public string HostPath;
   public byte[] HostBytes;
   public byte[] CoreBytes;
   public int CoreBase;
   public string Mode;
   public string Description;
  }

  static Payload Load(string full) {
   if (!File.Exists(full)) throw new FileNotFoundException("找不到目标文件", full);

   if (Base(full).Equals(CoreName, StringComparison.OrdinalIgnoreCase)) {
    var core = File.ReadAllBytes(full);
    return new Payload { HostPath = full, HostBytes = core, CoreBytes = core, CoreBase = 0, Mode = "core", Description = "独立 " + CoreName };
   }

   var bytes = File.ReadAllBytes(full);
   long header;
   if (TryFindBundle(bytes, out header)) {
    var bundle = ReadBundle(bytes, header);
    var entry = bundle.Entries.FirstOrDefault(item => Base(item.Name).Equals(CoreName, StringComparison.OrdinalIgnoreCase));
    if (entry == null) throw new InvalidDataException("这个单文件程序里没有 " + CoreName + "，不像是 PCL CE。");
    if (entry.CompressedSize != 0) throw new InvalidDataException("bundle 中的 " + CoreName + " 是压缩存储的，暂不支持。");
    if (entry.Size < 64 || entry.Offset < 0 || entry.Offset + entry.Size > bytes.Length) throw new InvalidDataException("bundle 条目越界，文件可能已损坏。");
    if (bytes[entry.Offset] != (byte)'M' || bytes[entry.Offset + 1] != (byte)'Z') throw new InvalidDataException("bundle 条目不是有效的 PE 文件。");
    var core = new byte[entry.Size];
    Array.Copy(bytes, entry.Offset, core, 0, entry.Size);
    return new Payload {
     HostPath = full,
     HostBytes = bytes,
     CoreBytes = core,
     CoreBase = (int)entry.Offset,
     Mode = "bundle",
     Description = "单文件 bundle（" + bundle.Major + "." + bundle.Minor + "，" + bundle.Entries.Count + " 个条目）"
    };
   }

   var sibling = Path.Combine(Path.GetDirectoryName(full), CoreName);
   if (File.Exists(sibling)) {
    var core = File.ReadAllBytes(sibling);
    return new Payload { HostPath = sibling, HostBytes = core, CoreBytes = core, CoreBase = 0, Mode = "core", Description = "同目录 " + CoreName };
   }

   throw new InvalidDataException("既不是单文件 bundle，同目录也没有 " + CoreName + "，不是 PCL CE 产物。");
  }

  static bool TryFindBundle(byte[] bytes, out long headerOffset) {
   headerOffset = 0;
   var searchEnd = bytes.Length;
   while (searchEnd > 16) {
    var index = LastIndexOf(bytes, BundleSignature, searchEnd);
    if (index < 8) return false;
    var candidate = BitConverter.ToInt64(bytes, index - 8);
    if (candidate > index + BundleSignature.Length && candidate < bytes.Length - 16) {
     headerOffset = candidate;
     return true;
    }
    searchEnd = index + BundleSignature.Length - 1;
   }
   return false;
  }

  static int LastIndexOf(byte[] haystack, byte[] needle, int end) {
   var limit = Math.Min(end, haystack.Length) - needle.Length;
   for (var i = limit; i >= 0; i--) {
    var match = true;
    for (var j = 0; j < needle.Length; j++) {
     if (haystack[i + j] != needle[j]) { match = false; break; }
    }
    if (match) return i;
   }
   return -1;
  }

  static BundleInfo ReadBundle(byte[] bytes, long headerOffset) {
   var pos = checked((int)headerOffset);
   var major = ReadUInt32(bytes, ref pos);
   var minor = ReadUInt32(bytes, ref pos);
   var count = ReadUInt32(bytes, ref pos);
   var id = ReadString(bytes, ref pos);
   if (major >= 2) {
    ReadInt64(bytes, ref pos);
    ReadInt64(bytes, ref pos);
    ReadInt64(bytes, ref pos);
    ReadInt64(bytes, ref pos);
    ReadUInt64(bytes, ref pos);
   }
   if (count > 200000) throw new InvalidDataException("bundle 条目数异常。");

   var entries = new List<BundleEntry>((int)count);
   for (var i = 0; i < count; i++) {
    var offset = ReadInt64(bytes, ref pos);
    var size = ReadInt64(bytes, ref pos);
    var compressed = major >= 6 ? ReadInt64(bytes, ref pos) : 0;
    var type = bytes[pos++];
    var name = ReadString(bytes, ref pos);
    entries.Add(new BundleEntry { Name = name, Offset = offset, Size = size, CompressedSize = compressed, Type = type });
   }
   return new BundleInfo { Major = major, Minor = minor, BundleId = id, Entries = entries };
  }

  static uint ReadUInt32(byte[] bytes, ref int pos) { var value = BitConverter.ToUInt32(bytes, pos); pos += 4; return value; }
  static ulong ReadUInt64(byte[] bytes, ref int pos) { var value = BitConverter.ToUInt64(bytes, pos); pos += 8; return value; }
  static long ReadInt64(byte[] bytes, ref int pos) { var value = BitConverter.ToInt64(bytes, pos); pos += 8; return value; }

  static string ReadString(byte[] bytes, ref int pos) {
   var length = 0;
   var shift = 0;
   while (true) {
    if (pos >= bytes.Length) throw new InvalidDataException("bundle 头部字符串越界。");
    var b = bytes[pos++];
    length |= (b & 0x7F) << shift;
    if ((b & 0x80) == 0) break;
    shift += 7;
    if (shift > 28) throw new InvalidDataException("bundle 字符串长度编码非法。");
   }
   if (length < 0 || pos + length > bytes.Length) throw new InvalidDataException("bundle 字符串越界。");
   var value = Encoding.UTF8.GetString(bytes, pos, length);
   pos += length;
   return value;
  }

  // ───────────────────────────── 目标方法定位 ─────────────────────────────

  static MethodLocation FindTargetMethod(byte[] dll) {
   int rva;
   using (var stream = new MemoryStream(dll, false)) {
    using (var assembly = AssemblyDefinition.ReadAssembly(stream, new ReaderParameters { InMemory = true, ReadSymbols = false })) {
     var type = assembly.MainModule.Types.FirstOrDefault(item => item.Namespace == TargetNamespace && item.Name == TargetTypeName);
     if (type == null) throw new InvalidDataException("找不到 " + TargetNamespace + "." + TargetTypeName + "，可能不是预期的 PCL CE 版本。");
     var method = type.Methods.FirstOrDefault(item => item.Name == TargetMethodName);
     if (method == null) throw new InvalidDataException("找不到 " + TargetMethodName + "，可能不是预期的 PCL CE 版本。");
     rva = method.RVA;
    }
   }
   if (rva <= 0) throw new InvalidDataException("目标方法没有 IL 方法体。");

   var bodyOffset = RvaToFileOffset(dll, rva);
   if (bodyOffset < 0 || bodyOffset + 1 > dll.Length) throw new InvalidDataException("方法体偏移越界。");

   var first = dll[bodyOffset];
   int codeOffset;
   int codeSize;
   bool fat;
   switch (first & 3) {
    case 2:
     codeSize = first >> 2;
     codeOffset = bodyOffset + 1;
     fat = false;
     break;
    case 3: {
     var flagsAndSize = BitConverter.ToUInt16(dll, bodyOffset);
     var headerDwords = (flagsAndSize >> 12) & 0xF;
     if (headerDwords < 3) throw new InvalidDataException("fat 方法头长度非法。");
     codeSize = (int)BitConverter.ToUInt32(dll, bodyOffset + 4);
     codeOffset = bodyOffset + headerDwords * 4;
     fat = true;
     break;
    }
    default:
     throw new InvalidDataException("目标方法不是合法的 IL 方法体。");
   }
   if (codeSize <= 0 || codeSize > 4096 || codeOffset + codeSize > dll.Length) throw new InvalidDataException("方法体长度异常：" + codeSize);

   var patched = codeSize == 2 && dll[codeOffset] == 0x16 && dll[codeOffset + 1] == 0x2A;
   return new MethodLocation { BodyOffset = bodyOffset, CodeOffset = codeOffset, CodeSize = codeSize, Fat = fat, Patched = patched };
  }

  static int RvaToFileOffset(byte[] pe, int rva) {
   var peOffset = BitConverter.ToInt32(pe, 0x3C);
   if (pe[peOffset] != (byte)'P' || pe[peOffset + 1] != (byte)'E') throw new InvalidDataException("不是有效的 PE 文件。");
   var coff = peOffset + 4;
   var sections = BitConverter.ToUInt16(pe, coff + 2);
   var optionalSize = BitConverter.ToUInt16(pe, coff + 16);
   var sectionBase = coff + 20 + optionalSize;
   for (var i = 0; i < sections; i++) {
    var at = sectionBase + i * 40;
    var virtualSize = BitConverter.ToInt32(pe, at + 8);
    var virtualAddress = BitConverter.ToInt32(pe, at + 12);
    var rawSize = BitConverter.ToInt32(pe, at + 16);
    var rawPointer = BitConverter.ToInt32(pe, at + 20);
    var span = Math.Max(virtualSize, rawSize);
    if (rva < virtualAddress || rva >= virtualAddress + span) continue;
    var delta = rva - virtualAddress;
    if (delta >= rawSize) throw new InvalidDataException("目标 RVA 落在未映射到文件的节区里。");
    return rawPointer + delta;
   }
   throw new InvalidDataException("无法把 RVA 0x" + rva.ToString("X") + " 映射到文件偏移。");
  }

  // ───────────────────────────── 工具 ─────────────────────────────

  static string Base(string path) { return Path.GetFileName(path.Replace('\\', '/')); }

  static string Hash(byte[] bytes) {
   using (var sha = SHA256.Create()) {
    return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
   }
  }

  static string Hash(string path) {
   using (var sha = SHA256.Create())
   using (var stream = File.OpenRead(path)) {
    return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
   }
  }

  static void Replace(string source, string destination) {
   for (var attempt = 0; ; attempt++) {
    try { File.Replace(source, destination, null); return; } catch (IOException e) {
     var code = e.HResult & 0xffff;
     if (attempt >= 20 || (code != 32 && code != 33)) throw;
     System.Threading.Thread.Sleep(100);
    }
   }
  }

  static void EnsureNotRunning(string path) {
   var name = Path.GetFileNameWithoutExtension(path);
   foreach (var process in System.Diagnostics.Process.GetProcessesByName(name)) {
    using (process) {
     string running = null;
     try { running = process.MainModule.FileName; } catch (System.ComponentModel.Win32Exception) { }
     if (string.Equals(running, Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase))
      throw new IOException("请先退出正在运行的启动器，再执行操作。");
    }
   }
  }
 }
}
