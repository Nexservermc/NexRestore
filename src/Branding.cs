using System;
using System.IO;
using System.Reflection;
using System.Windows.Media.Imaging;

namespace NexRestore {
 public static class Branding {
  public static BitmapSource Image(string resource) {
   using (var stream = Resource(resource)) {
    var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
    var image = decoder.Frames[0];
    image.Freeze();
    return image;
   }
  }

  static Stream Resource(string name) {
   var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
   if (stream == null) throw new FileNotFoundException("缺少内嵌资源：" + name);
   return stream;
  }
 }
}
