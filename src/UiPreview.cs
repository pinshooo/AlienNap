using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AlienNap {
 static class UiPreview {
  public static int Save(string directory){
   try{
    Directory.CreateDirectory(directory);
    foreach(string language in new[]{"en","ja"}){
     UiLanguage.Select(language);
     SavePanel(directory,language,410);
     SavePanel(directory,language,260);
    }
    return 0;
   }catch(System.Exception error){
    File.WriteAllText(Path.Combine(directory,"preview-error.txt"),error.GetType().Name+": "+error.Message);
    return 1;
   }
  }
  static void SavePanel(string directory,string language,int width){
   var panel=new Panel(false,true);
   var content=panel.PreviewContent(true);
   const int height=1220;
   var size=new Size(width,height);
   content.Measure(size);
   content.Arrange(new Rect(size));
   content.UpdateLayout();
   var visual=new DrawingVisual();
   using(var drawing=visual.RenderOpen()){
    drawing.DrawRectangle(panel.Background,null,new Rect(size));
    drawing.DrawRectangle(new VisualBrush(content){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(size),Stretch=Stretch.Fill},null,new Rect(size));
   }
   var bitmap=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
   bitmap.Render(visual);
   var encoder=new PngBitmapEncoder();
   encoder.Frames.Add(BitmapFrame.Create(bitmap));
   using(var output=File.Create(Path.Combine(directory,"panel-"+language+"-"+width+".png")))encoder.Save(output);
  }
 }
}
