using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace AlienNap {
 enum HistoryKind { All, Power, Brightness, Error, App }

 sealed class HistoryEntry {
  public DateTimeOffset Time { get; private set; }
  public HistoryKind Kind { get; private set; }
  public string Description { get; private set; }

  public override string ToString(){
   return Time.ToLocalTime().ToString("yyyy/MM/dd HH:mm:ss")+"    "+UiLanguage.Render(Description);
  }

  public static HistoryEntry Parse(string line){
   int separator=line.IndexOf(' ');
   DateTimeOffset time;
   if(separator<0||!DateTimeOffset.TryParseExact(line.Substring(0,separator),"o",CultureInfo.InvariantCulture,DateTimeStyles.None,out time))return null;
   string detail=line.Substring(separator+1);
   var kind=HistoryKind.Power;
   switch(detail){
    case "sleep automatic":detail=UiLanguage.Text("PowerNapで自動消灯");break;
    case "sleep manual":detail=UiLanguage.Text("手動で消灯");break;
    case "wake verified":detail=UiLanguage.Text("モニターの復帰を確認");break;
    case "screensaver=True":detail=UiLanguage.Text("スクリーンセーバーを検出");break;
    case "screensaver=False":detail=UiLanguage.Text("スクリーンセーバーは停止中");break;
    case "screensaver=unknown":detail=UiLanguage.Text("スクリーンセーバーの状態を取得できませんでした");kind=HistoryKind.Error;break;
    case "独立復帰監視: wake送信成功":detail=UiLanguage.Text("安全確認テストで復帰コマンドを送信");break;
    case "独立復帰監視: 電源Onを確認":detail=UiLanguage.Text("安全確認テストでモニターの復帰を確認");break;
    case "利用者が未復帰記録と安全確認を解除":detail="利用者が未復帰記録と安全確認を解除";break;
    case "起動後の読み取りで前回の復帰を確認":detail=UiLanguage.Text("起動時に前回の消灯からの復帰を確認");break;
    case "起動":detail=UiLanguage.Text("AlienNapを起動");kind=HistoryKind.App;break;
    default:
     int value;
     if(detail.StartsWith("brightness=",StringComparison.Ordinal)&&int.TryParse(detail.Substring(11),out value)&&value>=0&&value<=100){
      kind=HistoryKind.Brightness;detail=UiLanguage.Text("輝度を ")+value+UiLanguage.Text("% に変更");
     }else if(detail.StartsWith("CLI",StringComparison.Ordinal)||detail.StartsWith("起動: AlienNap ",StringComparison.Ordinal)){
      kind=HistoryKind.App;
     }else if(detail.StartsWith("外部点灯を確認: ",StringComparison.Ordinal)||detail.StartsWith("手動スクリーンセーバー",StringComparison.Ordinal)||detail.StartsWith("電源イベント: ",StringComparison.Ordinal)||detail.StartsWith("セッションイベント: ",StringComparison.Ordinal)||detail.StartsWith("消灯要求を送信前に取り消し",StringComparison.Ordinal)||detail.StartsWith("消灯送信後に取り消し条件を検出",StringComparison.Ordinal)||detail.EndsWith("の状態確認: 正常",StringComparison.Ordinal)){
      kind=HistoryKind.Power;
     }else if(detail.StartsWith("復帰後の輝度取得成功: ",StringComparison.Ordinal)){
      kind=HistoryKind.Brightness;
     }else if(detail.StartsWith("手動復帰確認成功",StringComparison.Ordinal)){
      detail=UiLanguage.Text("安全確認テストに成功");
     }else{
      kind=HistoryKind.Error;
      int prefix=detail.IndexOf("Exception: ",StringComparison.Ordinal);
      if(prefix>=0)detail=detail.Substring(prefix+"Exception: ".Length);
     }
     break;
   }
   return new HistoryEntry{Time=time,Kind=kind,Description=detail};
  }

  public static List<HistoryEntry> Read(string directory){
   var entries=new List<HistoryEntry>();
   if(!Directory.Exists(directory))return entries;
   var files=Directory.GetFiles(directory,"app-*.log").Concat(new[]{Path.Combine(directory,"app.log")});
   foreach(string path in files){
    try{
     using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
     using(var reader=new StreamReader(stream)){
      string line;
      while((line=reader.ReadLine())!=null){
       var entry=Parse(line);
       if(entry!=null)entries.Add(entry);
      }
     }
    }catch(FileNotFoundException){/* A log may rotate while the history is loading. */}
   }
   return entries.OrderByDescending(entry=>entry.Time).ToList();
  }
 }

 sealed class HistoryWindow:Window {
  readonly ListBox list;
  readonly ComboBox filter;
  readonly Button refresh;
  readonly TextBlock status;
  List<HistoryEntry> entries=new List<HistoryEntry>();

  public HistoryWindow(bool light){
   Title=UiLanguage.Text("AlienNap · 履歴");Icon=AppIcon.Window;Width=580;Height=440;MinWidth=320;MinHeight=250;
   FontFamily=new FontFamily("Segoe UI");FontSize=13;
   Background=light?Brushes.WhiteSmoke:new SolidColorBrush(Color.FromRgb(28,30,36));
   Foreground=light?Brushes.Black:Brushes.White;
   var root=new DockPanel{Margin=new Thickness(16)};
   var toolbar=new DockPanel{Margin=new Thickness(0,0,0,10)};
   refresh=new Button{Content=UiLanguage.Text("更新"),Padding=new Thickness(12,4,12,4)};
   DockPanel.SetDock(refresh,Dock.Right);toolbar.Children.Add(refresh);
   filter=new ComboBox{Margin=new Thickness(0,0,10,0),SelectedIndex=-1,ItemsSource=new[]{UiLanguage.Text("すべて"),UiLanguage.Text("PowerNap・電源"),UiLanguage.Text("輝度"),UiLanguage.Text("エラー"),UiLanguage.Text("アプリ")}};
   System.Windows.Automation.AutomationProperties.SetName(filter,UiLanguage.Text("履歴の種類"));
   toolbar.Children.Add(filter);DockPanel.SetDock(toolbar,Dock.Top);root.Children.Add(toolbar);
   status=new TextBlock{Margin=new Thickness(0,0,0,8),TextWrapping=TextWrapping.Wrap};
   DockPanel.SetDock(status,Dock.Top);root.Children.Add(status);
   list=new ListBox{Background=Background,Foreground=Foreground};
   var row=new FrameworkElementFactory(typeof(TextBlock));
   row.SetBinding(TextBlock.TextProperty,new System.Windows.Data.Binding());
   row.SetValue(TextBlock.TextWrappingProperty,TextWrapping.Wrap);
   row.SetValue(FrameworkElement.MarginProperty,new Thickness(4,3,4,3));
   list.ItemTemplate=new DataTemplate{VisualTree=row};
   ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Disabled);
   root.Children.Add(list);Content=root;
   filter.SelectedIndex=0;
   filter.SelectionChanged+=(s,e)=>ShowEntries();
   refresh.Click+=async(s,e)=>await Reload();
   Loaded+=async(s,e)=>await Reload();
  }
  void ShowEntries(){
   var kind=(HistoryKind)filter.SelectedIndex;
   var rows=kind==HistoryKind.All?entries:entries.Where(x=>x.Kind==kind).ToList();
   list.ItemsSource=rows;
   status.Text=rows.Count==0?UiLanguage.Text("該当する履歴はありません。"):rows.Count.ToString("N0")+UiLanguage.Text("件 · 新しい順");
  }
  async Task Reload(){
   refresh.IsEnabled=false;
   status.Text=UiLanguage.Text("履歴を読み込んでいます…");
   try{entries=await Task.Run(()=>HistoryEntry.Read(Store.Dir));ShowEntries();}
   catch(Exception e){status.Text=UiLanguage.Text("履歴の読み込みに失敗しました。 ")+e.Message;}
   finally{refresh.IsEnabled=true;}
  }
 }
}
