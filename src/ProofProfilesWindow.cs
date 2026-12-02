using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace AlienNap {
 sealed class ProofProfilesWindow:Window {
  readonly Func<ProofProfile,string,bool,Task<bool>> change;
  readonly ListBox list;
  readonly TextBox name;
  readonly TextBlock details, status;
  readonly Button rename, delete, clear;
  IReadOnlyList<ProofProfile> entries=new ProofProfile[0];
  ProofConfiguration current;
  bool editing;

  public ProofProfilesWindow(Window owner,Func<ProofProfile,string,bool,Task<bool>> change){
   this.change=change;
   ShowInTaskbar=false;
   WindowStartupLocation=WindowStartupLocation.CenterOwner;
   Title=UiLanguage.Text("安全確認済みの構成");
   Icon=AppIcon.Window;
   Width=530;Height=490;MinWidth=350;MinHeight=410;
   FontFamily=owner.FontFamily;FontSize=owner.FontSize;
   Background=owner.Background;Foreground=owner.Foreground;
   Resources[typeof(Button)]=owner.FindResource(typeof(Button));

   var root=new DockPanel{Margin=new Thickness(16)};
   var header=new DockPanel{Margin=new Thickness(0,0,0,8)};
   clear=new Button{Content=UiLanguage.Text("すべて削除")};
   DockPanel.SetDock(clear,Dock.Right);header.Children.Add(clear);
   status=new TextBlock{TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
   header.Children.Add(status);DockPanel.SetDock(header,Dock.Top);root.Children.Add(header);

   var editor=new StackPanel{Margin=new Thickness(0,10,0,0)};
   DockPanel.SetDock(editor,Dock.Bottom);root.Children.Add(editor);
   details=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,8)};
   editor.Children.Add(details);
   var nameLabel=new Label{Content=UiLanguage.Text("構成名"),Foreground=Foreground,Padding=new Thickness(0,0,0,4)};
   name=new TextBox{MaxLength=ProofProfiles.NameLimit,Padding=new Thickness(5),VerticalContentAlignment=VerticalAlignment.Center};
   nameLabel.Target=name;editor.Children.Add(nameLabel);editor.Children.Add(name);
   var actions=new WrapPanel{Margin=new Thickness(0,5,0,0)};
   rename=new Button{Content=UiLanguage.Text("名前を保存")};
   delete=new Button{Content=UiLanguage.Text("選択した構成を削除")};
   actions.Children.Add(rename);actions.Children.Add(delete);editor.Children.Add(actions);

   list=new ListBox{Background=Background,Foreground=Foreground};
   AutomationProperties.SetName(list,Title);
   ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Disabled);
   root.Children.Add(list);Content=root;
   list.SelectionChanged+=(s,e)=>ShowSelection(true);
   rename.Click+=async(s,e)=>await Apply(name.Text,false);
   delete.Click+=async(s,e)=>await Apply(null,false);
   clear.Click+=async(s,e)=>{
    if(MessageBox.Show(this,UiLanguage.Text("安全確認済みの構成をすべて削除しますか？ 次回の消灯には安全確認テストが必要です。"),
      Title,MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes)await Apply(null,true);
   };
  }

  ProofProfile Selected {get{return list.SelectedIndex>=0?entries[list.SelectedIndex]:null;}}
  internal static void UpdateSafely(Action update,Action<Exception> report){
   try{update();}
   catch(Exception error){report(error);}
  }
  internal void Update(IReadOnlyList<ProofProfile> profiles,ProofConfiguration observed){
   current=observed;
   status.Text=EntriesLabel(profiles.Count);
   if(!entries.SequenceEqual(profiles)){
    var selected=Selected;
    int index=list.SelectedIndex;
    list.Items.Clear();
    entries=profiles;
    for(int i=0;i<entries.Count;i++){
     var row=new TextBlock{TextWrapping=TextWrapping.Wrap};
     list.Items.Add(new ListBoxItem{Content=row,Foreground=Foreground});
    }
    int kept=entries.ToList().IndexOf(selected);
    list.SelectedIndex=kept>=0?kept:Math.Min(Math.Max(index,0),entries.Count-1);
   }
   for(int i=0;i<entries.Count;i++){
    var profile=entries[i];
    var row=(TextBlock)((ListBoxItem)list.Items[i]).Content;
    row.Text=(profile.Name.Length==0?string.Format(UiLanguage.Text("構成 {0}"),i+1):profile.Name)+" · "+MatchLabel(profile);
   }
   ShowSelection(false);
  }
  static string EntriesLabel(int count){
   return count==0?UiLanguage.Text("安全確認済みの構成はありません。"):
    string.Format(UiLanguage.Text("{0} / {1} 件"),count,ProofProfiles.Limit);
  }
  string MatchLabel(ProofProfile profile){
   return UiLanguage.Text(profile.RequiresConfirmation?"旧設定から移行 · 配置の再確認が必要":
    current==null?"現在の構成を確認中":profile.Matches(current)?"現在の構成と一致":"現在の構成と不一致");
  }
  void ShowSelection(bool resetName){
   var profile=Selected;
   name.IsEnabled=rename.IsEnabled=delete.IsEnabled=profile!=null&&!editing;
   clear.IsEnabled=entries.Count>0&&!editing;
   if(resetName||profile==null)name.Text=profile==null?"":profile.Name;
   details.Text=profile==null?"":string.Format(UiLanguage.Text("対象モニター {0} · 接続モニター {1} 台\n安全確認日時 {2}"),
    "AW3426DW",profile.MonitorCount,profile.VerifiedAt.HasValue
    ?profile.VerifiedAt.Value.ToLocalTime().ToString("g",CultureInfo.GetCultureInfo(UiLanguage.Japanese?"ja-JP":"en-US"))
    :UiLanguage.Text("記録なし"));
  }
  async Task Apply(string newName,bool clearAll){
   if(editing)return;
   var selected=Selected;
   if(!clearAll&&selected==null)return;
   editing=true;ShowSelection(false);
   try{
    if(!await change(selected,newName,clearAll))
     status.Text=UiLanguage.Text("構成を変更できませんでした。復帰や通信が完了してから再試行してください。");
   }finally{editing=false;ShowSelection(false);}
  }
 }
}
