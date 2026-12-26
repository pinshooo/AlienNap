using System;
using System.IO;
using System.Xml.Linq;
using System.Threading.Tasks;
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
     SaveProfiles(directory,language);
    }
    return 0;
   }catch(System.Exception error){
    File.WriteAllText(Path.Combine(directory,"preview-error.txt"),error.GetType().Name+": "+error.Message);
    return 1;
   }
  }
  static void SaveProfiles(string directory,string language){
   var owner=new Panel(false,true);
   var window=new ProofProfilesWindow(owner,(profile,name,clear)=>Task.FromResult(false));
   var archive=new DisplayArchive(null);
   var profiles=new ProofProfiles();
   var date=new DateTimeOffset(2026,12,12,6,15,0,TimeSpan.Zero);
   var saved=Tests.SampleDisplay(3440,3440);
   var current=Tests.SampleDisplay(2560,3440);
   var expected=ProofConfiguration.Read(saved);
   profiles.Confirm(expected,date,language=="ja"?"デスクトップ":"Desktop");
   archive.Remember(profiles.Match(expected),saved,true,date);
   window.Update(profiles.Entries,ProofConfiguration.Read(current),DisplayState.Mismatch,archive,
    DisplayDetails.Capture(current,null,date.AddMinutes(5),false));
   SaveVisual(Path.Combine(directory,"profiles-"+language+".png"),(FrameworkElement)window.Content,window.Background,860,628);
  }
  static void SavePanel(string directory,string language,int width){
   var panel=new Panel(false,true);
   var content=panel.PreviewContent(true);
   SaveVisual(Path.Combine(directory,"panel-"+language+"-"+width+".png"),content,panel.Background,width,1220);
  }
  static void SaveVisual(string path,FrameworkElement content,Brush background,int width,int height){
   var size=new Size(width,height);
   content.Measure(size);
   content.Arrange(new Rect(size));
   content.UpdateLayout();
   var visual=new DrawingVisual();
   using(var drawing=visual.RenderOpen()){
    drawing.DrawRectangle(background,null,new Rect(size));
    drawing.DrawRectangle(new VisualBrush(content){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(size),Stretch=Stretch.Fill},null,new Rect(size));
   }
   var bitmap=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
   bitmap.Render(visual);
   var encoder=new PngBitmapEncoder();
   encoder.Frames.Add(BitmapFrame.Create(bitmap));
   using(var output=File.Create(path))encoder.Save(output);
  }
 }
}
