using System;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Xml.Linq;
using Microsoft.Win32;
using Forms=System.Windows.Forms;

namespace AlienNap {
static class AppIcon {
 const string ResourceName="AlienNap.ico";
 static readonly Lazy<ImageSource> window=new Lazy<ImageSource>(()=>{
  using(var stream=typeof(AppIcon).Assembly.GetManifestResourceStream(ResourceName)){
   var icon=BitmapFrame.Create(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
   icon.Freeze();
   return icon;
  }
 });
 internal static ImageSource Window {get{return window.Value;}}
 internal static System.Drawing.Icon Tray(){
  using(var stream=typeof(AppIcon).Assembly.GetManifestResourceStream(ResourceName))
   return new System.Drawing.Icon(stream,Forms.SystemInformation.SmallIconSize);
 }
}
static class Entry {
 [STAThread] public static int Main(string[] args){
  if(args.SequenceEqual(new[]{"--help"})||args.SequenceEqual(new[]{"--control","--help"}))return ShowHelp();
  if(args.Length>0&&args[0]=="--control"){
   if(args.Length<2||args.Length>3)return (int)ControlResult.Invalid;
   return (int)ControlPipe.Send(ControlCommand.Parse(string.Join(" ",args.Skip(1))),ControlPipe.Name);
  }
  if(args.Length>0&&(args[0]=="--worker"||args[0]=="--guardian"))return (int)ControlResult.Rejected;
  if(args.Length==3&&args[0]=="--internal")return RunChild(args[1],args[2]);
  if(args.Length==4&&args[0]=="--selftest"&&args[1]=="guardian")
   return TestGuardian.Run(args[2],1500,0,0,()=>args[3]=="success");
  if(args.Length==3&&args[0]=="--selftest"&&args[1]=="hold")return Tests.HoldFixture(args[2]);
  if(args.Length==6&&args[0]=="--selftest"&&args[1]=="watch-guardian")return Tests.WatchGuardianFixture(args[2],args[3],args[4],args[5]);
  if(args.Length==4&&args[0]=="--selftest"&&args[1]=="log-writer")return Tests.LogWriterFixture(args[2],args[3]);
  if(args.Length==3&&args[0]=="--selftest"&&args[1]=="screenshots")return UiPreview.Save(args[2]);
  if(args.Length==3&&args[0]=="--selftest"&&args[1]=="peer")return Tests.PeerFixture(args[2]);
  if(args.Length>0&&args[0]=="--selftest")return Tests.Run();
  if(args.Length>0&&!args.SequenceEqual(new[]{"--tray"}))return (int)ControlResult.Invalid;
  if(!LocalBoundary.IsConsole||LocalBoundary.IsElevatedAdministrator())return (int)ControlResult.Rejected;
  bool created;using(var mutex=new Mutex(true,"Local\\AlienNap-AW3426DW-v1",out created)){
   if(!created){Directory.CreateDirectory(Store.Dir);File.WriteAllText(Path.Combine(Store.Dir,"show-panel"),"");return 0;}
   using(var machine=LocalBoundary.MachineMutex("Resident")){
    if(machine==null){
     Exception languageError;
     UiLanguage.Select((string)Store.Load(out languageError).Attribute("language"));
     MessageBox.Show(UiLanguage.Text("PC全体の排他ロックを開けないため、AlienNapを起動できません。"),"AlienNap",MessageBoxButton.OK,MessageBoxImage.Error);
     return (int)ControlResult.Unavailable;
    }
    if(!LocalBoundary.Acquire(machine,0))return (int)ControlResult.Unavailable;
    try{return RunApp(args);}
    finally{machine.ReleaseMutex();}
   }
  }
 }
 internal static bool ValidWorkerFields(string[] fields){
  if(fields.Length<5||fields.Length>7||fields.Any(f=>f.Contains("\r")))return false;
  switch(fields[0]){
   case "sleep":return fields.Length==7&&Store.ValidRequestId(fields[5])&&ProofConfiguration.IsFingerprint(fields[6]);
   case "recover":case "wake":return fields.Length==6&&Store.ValidRequestId(fields[5]);
   case "recover-explicit":case "recover-legacy":case "wake-legacy":
   case "brightness":case Worker.BrightnessReadCommand:case "status":case "scan":case "capabilities":
    return fields.Length==5;
   default:return false;
  }
 }
 internal static bool ValidGuardianFields(string[] fields){
  return (fields.Length==3||(fields.Length==4&&fields[3]=="watch"))&&
   Worker.ValidIdentity(fields[0])&&Store.ValidRequestId(fields[1])&&!fields[2].Contains("\r");
 }
 static int RunChild(string role,string ticket){
  uint parentPid;
  string request=ChildRequest.Receive(ticket,out parentPid);
  if(request==null)return (int)ControlResult.Rejected;
  if(role=="audit")return request=="fixture"?0:1;
  string[] fields=request.Split('\n');
  if(role=="guardian"&&ValidGuardianFields(fields)){
   UiLanguage.Select(fields[2]);
   bool watch=fields.Length==4&&fields[3]=="watch";
   return watch?Client.WatchRescue(fields[0],fields[1],parentPid):Client.Rescue(fields[0],fields[1]);
  }
  if(role!="worker")return (int)ControlResult.Invalid;
  return DispatchWorker(fields,Worker.Run);
 }
 internal static int DispatchWorker(string[] fields,Func<string[],int,string,string,int> run){
  int value,deadline;
  if(!ValidWorkerFields(fields)||!int.TryParse(fields[2],out value)||!int.TryParse(fields[3],out deadline))
   return (int)ControlResult.Invalid;
  UiLanguage.Select(fields[4]);
  string requestId=fields.Length>=6?fields[5]:null;
  if(fields[0]=="recover-legacy")fields[0]="recover";
  if(fields[0]=="wake-legacy")fields[0]="wake";
  var command=fields[1].Length==0?new[]{"--worker",fields[0]}:new[]{"--worker",fields[0],fields[1],fields[2]};
  return run(command,deadline,requestId,fields.Length==7?fields[6]:null);
 }
 static int RunApp(string[] args){
   Exception languageError;
   UiLanguage.Select((string)Store.Load(out languageError).Attribute("language"));
   Store.Log("起動: AlienNap "+Store.Version);
   System.Windows.Media.RenderOptions.ProcessRenderMode=System.Windows.Interop.RenderMode.SoftwareOnly;
   var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
   try{
    var win=new Panel(args.Contains("--tray"));
    app.DispatcherUnhandledException+=(s,e)=>{win.ReportUnexpected(e.Exception);e.Handled=true;};
    return app.Run(win);
   }catch(Exception error){
    Store.Log(UiLanguage.Text("初期化失敗: ")+Store.FormatException(error));
    Exception settingsError;
    if((bool?)Store.Load(out settingsError).Attribute("notifications")!=false){
     try{
      using(var appIcon=AppIcon.Tray())
      using(var icon=new Forms.NotifyIcon{Icon=appIcon,Text="AlienNap",Visible=true}){
       var frame=new DispatcherFrame();
       var timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(7)};
       timer.Tick+=(s,e)=>{timer.Stop();frame.Continue=false;};
       icon.BalloonTipClicked+=(s,e)=>{timer.Stop();frame.Continue=false;};
       icon.ShowBalloonTip(6000,UiLanguage.Text("AlienNapを起動できません"),UiLanguage.Text("再起動しても直らない場合は、%LOCALAPPDATA%\\AlienNap の app.log を確認してください。"),Forms.ToolTipIcon.None);
       timer.Start();
       Dispatcher.PushFrame(frame);
      }
     }catch(Exception notificationError){Store.Log(UiLanguage.Text("初期化失敗の通知: ")+Store.FormatException(notificationError));}
    }
    return 1;
   }
 }
 [System.Runtime.InteropServices.DllImport("kernel32.dll")]
 static extern bool AttachConsole(uint process);
 static int ShowHelp(){
  Exception error;
  UiLanguage.Select((string)Store.Load(out error).Attribute("language"));
  try{
   var output=Console.OpenStandardOutput();
   if(output==Stream.Null&&AttachConsole(uint.MaxValue))output=Console.OpenStandardOutput();
   using(var writer=new StreamWriter(output,new System.Text.UTF8Encoding(false))){
    writer.WriteLine("AlienNap "+Store.Version);
    writer.WriteLine(UiLanguage.Japanese?"使用方法:":"Usage:");
    writer.WriteLine("  AlienNap.exe [--tray]");
    writer.WriteLine("  AlienNap.exe --control sleep|wake|refresh|screensaver");
    writer.WriteLine("  AlienNap.exe --control brightness <0-100>");
    writer.WriteLine("  AlienNap.exe --control powernap on|off|toggle");
    writer.WriteLine(UiLanguage.Japanese?"常駐中の同一ユーザー・セッションに送信します。終了コードはCLI資料を参照してください。":
     "Commands go to a running instance in the same user session. See the CLI guide for exit codes.");
   }
   return 0;
  }catch(IOException){return (int)ControlResult.Unavailable;}
 }
}
sealed partial class Panel:Window {
 readonly int[] presetValues = {25, 50, 75, 100};
 readonly Button[] presetButtons = new Button[4];
 readonly TextBox[] presetInputs = new TextBox[4];
 double windowWidth, windowHeight;
 HistoryWindow historyWindow;
 ProofProfilesWindow profilesWindow;
 ProofProfiles proofs;
 ProofConfiguration observedConfiguration;
 string savedStopReason;
 bool migrateProofs;
 TimeSpan topologySettlesAt;
  readonly DisplayChangeNotification displayChanges=new DisplayChangeNotification();
 string sleepIdentity="";
 readonly WakeRetry recovery=new WakeRetry();
 readonly PendingCleanup cleanup=new PendingCleanup();
 readonly DetectionRetry detection=new DetectionRetry();
 readonly MonitorHealth health=new MonitorHealth();
 readonly PowerSignals powerSignals=new PowerSignals();
 readonly SessionAvailability sessionState=new SessionAvailability();
 readonly ProofTargetChange proofTargetChange=new ProofTargetChange();
 readonly AlertEpisodes alerts=new AlertEpisodes();
 readonly Exception settingsLoadError;
 readonly bool incompatibleProof;
 bool notificationsEnabled,resumeWakePending;
 string languageSelection;
 TimeSpan? lastTick;
 bool deferredGap,readingDisplay;
 TimeSpan detectionWakeUntil;
 int detectionWakeVersion;
 string detectingTarget,requestedDisplay;
 string startupRecordPath;
 int startupReadsLeft;
 bool unreadableRecord;
 readonly PostWakeBrightness postWakeBrightness=new PostWakeBrightness();
 readonly ManualWakeHold manualWakeHold=new ManualWakeHold();
 readonly DisplayReadRetry displayReadRetry=new DisplayReadRetry();
 ControlPipe controlPipe;
 ManualSaver manualSaver;
 IntPtr displayPowerNotification;
 string pendingControlWake,pendingControlRefresh;
 bool manualWakeRequested;
 readonly System.Diagnostics.Stopwatch recoveryClock=System.Diagnostics.Stopwatch.StartNew();
 bool sessionEnding, quitRequested, confirmingReset, proofSavePending, pendingWriteBlocked, startupPending, wakeAfterDetection, recoveryRunning;
 int sessionVersion, automaticSleepFailures;
 string recoveryNotice="", targetDisplay="";
 Button resetPending;
 IntPtr monitorNotifications;
 FileSystemWatcher panelSignal;
 TestGuardian guardian;
 volatile SleepCancellation activeSleep;
 bool activeSleepAutomatic;
 string pendingRequestId;
 int brightnessInputVersion;
 bool sleepFailedThisSaver, holdUntilSaverStops, waitingForExpectedTopology;
 TextBlock connection,percent,message,proofText,saverText; Slider slider;CheckBox nap,startup,light; TextBox delay;Button test,sleep,wake;StackPanel settings;
 Forms.NotifyIcon tray;
 System.Drawing.Icon trayIcon;
 DispatcherTimer timer,debounce; bool internalChange,busy,ticking,quitting,owned,sleeping,testing,verified,suspended;string identity="",proofTopology="",inventory="";TimeSpan? saverSince;bool editingDelay;TextBlock delayError;int topologyVersion;bool? previousSaver;bool launchedHidden,desiredNap;int? pendingBrightness;int desiredBrightness;XElement config;
 public Panel(bool hidden,bool preview=false){
  launchedHidden=hidden;
  previewOnly=preview;
  archive=new DisplayArchive(preview?null:Path.Combine(Store.Dir,"display-details.xml"));
  config=preview?new XElement("settings",new XAttribute("nap",true)):Store.Load(out settingsLoadError);
  languageSelection=UiLanguage.Normalize((string)config.Attribute("language"));
  desiredNap=(bool?)config.Attribute("nap")==true;
  notificationsEnabled=(bool?)config.Attribute("notifications")!=false;
  Title="AlienNap "+Store.Version+" · AW3426DW";MinWidth=260;MinHeight=300;ResizeMode=ResizeMode.CanResize;WindowStartupLocation=WindowStartupLocation.CenterScreen;ShowInTaskbar=true;FontFamily=new FontFamily("Segoe UI");FontSize=14;
  Icon=AppIcon.Window;
  Width=windowWidth=ReadWindowSize("width",410,MinWidth);
  Height=windowHeight=ReadWindowSize("height",620,MinHeight);
  proofs=ProofProfiles.Load(config,out incompatibleProof,out migrateProofs);
  if(!preview&&!archive.Load(proofs))Store.Log("display details: missing or invalid records");
  savedStopReason=(string)config.Attribute("napStopReason")??"";
  if(incompatibleProof){
   savedStopReason=UiLanguage.Text("保存済みの安全確認は、この版の安全確認方式と互換性がありません。安全確認テストが必要です。");
   Store.Log(UiLanguage.Text("安全確認方式の不一致: 記録された方式=")+UiLanguage.Text("???"));
  }
  if(!preview)ReadStartupRecord(Store.PendingPath,true);
  var scroll=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};var root=new StackPanel{Margin=new Thickness(20)};scroll.Content=root;Content=scroll;
  root.Children.Add(new TextBlock{Text="AlienNap",FontSize=26,FontWeight=FontWeights.SemiBold});
  root.Children.Add(new TextBlock{Text=UiLanguage.Text("AW3426DW 専用モニター管理"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,18),Opacity=.7});
  connection=Text(root,UiLanguage.Text("接続を確認中…"));percent=Text(root,"—",34);slider=new Slider{Minimum=0,Maximum=100,TickFrequency=1,IsSnapToTickEnabled=true,Margin=new Thickness(0,10,0,12),IsEnabled=false};root.Children.Add(slider);
  var presets=new UniformGrid{Columns=4};
  presets.SizeChanged+=(s,e)=>presets.Columns=e.NewSize.Width<285?2:4;
  for(int i=0;i<presetValues.Length;i++){
   int slot=i, savedValue;
   if(TryPreset((string)config.Attribute("preset"+(i+1)),out savedValue))presetValues[i]=savedValue;
   presetButtons[i]=Button(presets,presetValues[i]+"%",async()=>{
    if(!slider.IsEnabled)return;
    debounce.Stop();
    brightnessInputVersion++;
    int value=presetValues[slot];
    internalChange=true;slider.Value=value;internalChange=false;
    await Brightness(value);
   });
  }
  root.Children.Add(presets);
  slider.ValueChanged+=(s,e)=>{percent.Text=((int)slider.Value)+"%";if(!internalChange){brightnessInputVersion++;desiredBrightness=(int)e.NewValue;debounce.Stop();debounce.Start();}};
  root.Children.Add(new Separator{Margin=new Thickness(0,16,0,12)});
  nap=new CheckBox{Content="PowerNap",IsChecked=desiredNap,Margin=new Thickness(0,0,0,8)};root.Children.Add(nap);nap.Click+=async(s,e)=>{
   await SetPowerNap(nap.IsChecked==true);
  };
  proofText=Text(root,UiLanguage.Text("モニターと接続構成を確認中…"));saverText=Text(root,UiLanguage.Text("スクリーンセーバー: 確認中"));
  var controls=new StackPanel{Orientation=Orientation.Horizontal};sleep=Button(controls,UiLanguage.Text("スリープ"),async()=>await Sleep(false));wake=Button(controls,UiLanguage.Text("復帰"),async()=>await Wake());root.Children.Add(controls);sleep.IsEnabled=false;
  resetPending=Button(root,UiLanguage.Text("未復帰の記録を解除…"),ResetPending);
  ShowPendingControl();
  test=Button(root,UiLanguage.Text("安全確認テスト（約15秒）"),async()=>await Verify());
  test.IsEnabled=!sleeping;
  Button(root,UiLanguage.Text("安全確認済みの構成"),()=>{ShowProofProfiles();return Task.CompletedTask;});
  message=Text(root,UiLanguage.Text("読み取り専用で接続状態を取得します。"));message.Margin=new Thickness(0,12,0,12);
  Button(root,UiLanguage.Text("履歴を表示"),()=>{ShowHistory();return Task.FromResult(0);});
  Button(root,UiLanguage.Text("設定 / 接続一覧"),()=>{settings.Visibility=settings.Visibility==Visibility.Visible?Visibility.Collapsed:Visibility.Visible;return Task.FromResult(0);});
  settings=new StackPanel{Visibility=Visibility.Collapsed};root.Children.Add(settings);
  Text(settings,"AlienNap "+Store.Version);
  Text(settings,UiLanguage.Japanese?"表示言語":"Display language");
  var languages=new ComboBox{Foreground=Brushes.Black,Background=Brushes.WhiteSmoke,ItemsSource=new[]{UiLanguage.Japanese?"Windowsに従う":"Windows default","日本語","English"},
   SelectedIndex=languageSelection=="ja"?1:languageSelection=="en"?2:0};
  languages.Resources[SystemColors.WindowBrushKey]=Brushes.WhiteSmoke;
  languages.Resources[SystemColors.WindowTextBrushKey]=Brushes.Black;
  languages.Resources[SystemColors.ControlTextBrushKey]=Brushes.Black;
  settings.Children.Add(languages);
  var languageNotice=Text(settings,UiLanguage.Japanese?"変更は次回起動時に反映されます。":"Changes take effect the next time you start AlienNap.");
  languageNotice.Visibility=Visibility.Collapsed;
  languages.SelectionChanged+=(s,e)=>{
   string previous=languageSelection;
   languageSelection=languages.SelectedIndex==1?"ja":languages.SelectedIndex==2?"en":"auto";
   try{WriteSettings(presetValues);languageNotice.Visibility=Visibility.Visible;}
   catch(Exception error){languageSelection=previous;SettingsError(error);}
  };
  var windowsNotifications=new CheckBox{Content=Caption(UiLanguage.Text("異常時のWindows通知")),IsChecked=notificationsEnabled,Margin=new Thickness(0,5,0,5)};
  settings.Children.Add(windowsNotifications);
  windowsNotifications.Click+=(s,e)=>{notificationsEnabled=windowsNotifications.IsChecked==true;Save();};
  Text(settings,UiLanguage.Text("輝度プリセット（0〜100%）"));
  var presetFields=new UniformGrid{Columns=4};
  for(int i=0;i<presetInputs.Length;i++){
   var field=new StackPanel{Margin=new Thickness(0,0,5,4)};
   var label=new Label{Content=UiLanguage.Text("枠 ")+(i+1),Padding=new Thickness(0,0,0,3),FontSize=12};
   presetInputs[i]=new TextBox{Text=presetValues[i].ToString(),MinWidth=34};
   label.Target=presetInputs[i];
   field.Children.Add(label);
   field.Children.Add(presetInputs[i]);
   presetFields.Children.Add(field);
  }
  settings.Children.Add(presetFields);
  var presetStatus=Text(settings,"");
  presetStatus.Visibility=Visibility.Collapsed;
  Button(settings,UiLanguage.Text("プリセットを保存"),()=>{
   var values=new int[presetValues.Length];
   for(int i=0;i<values.Length;i++){
    if(TryPreset(presetInputs[i].Text,out values[i]))continue;
    presetStatus.Text=UiLanguage.Text("各枠に0〜100の整数を入力してください。");
    presetStatus.Visibility=Visibility.Visible;
    presetInputs[i].Focus();
    presetInputs[i].SelectAll();
    return Task.FromResult(0);
   }
   try{WriteSettings(values);}catch(Exception error){SettingsError(error);return Task.FromResult(0);}
   for(int i=0;i<values.Length;i++){
    presetValues[i]=values[i];
    presetInputs[i].Text=values[i].ToString();
    presetButtons[i].Content=values[i]+"%";
   }
   presetStatus.Text=UiLanguage.Text("プリセットを保存しました。");
   presetStatus.Visibility=Visibility.Visible;
   return Task.FromResult(0);
  });
  Text(settings,UiLanguage.Text("スクリーンセーバー開始後の追加待機秒数"));
  delay=new TextBox{Text=SavedDelayText,Margin=new Thickness(0,4,0,8)};
  settings.Children.Add(delay);
  delayError=Text(settings,"");
  int initialDelay;
  ShowDelayError(!TryDelay(SavedDelayText,out initialDelay));
  delay.TextChanged+=(s,e)=>{
   editingDelay=true;
   saverSince=null;
   CancelPendingSleep(true);
   ShowDelayError(false);
  };
  delay.LostFocus+=(s,e)=>CommitDelay();
  startup=new CheckBox{Content=Caption(UiLanguage.Text("Windows起動時にトレイへ起動")),Margin=new Thickness(0,5,0,5)};
  if(!preview)using(var k=Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run")){startup.IsChecked=k!=null&&k.GetValue("AlienNap")!=null;}
  settings.Children.Add(startup);startup.Click+=(s,e)=>{try{using(var k=Registry.CurrentUser.CreateSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run")){if(startup.IsChecked==true)k.SetValue("AlienNap","\""+Store.Exe+"\" --tray");else k.DeleteValue("AlienNap",false);}Save();}catch(Exception ex){Error(ex);}};
  light=new CheckBox{Content=UiLanguage.Text("ライトモード"),IsChecked=(string)config.Attribute("light")=="true",Margin=new Thickness(0,5,0,5)};settings.Children.Add(light);light.Click+=(s,e)=>{Theme();Save();};
  Button(settings,UiLanguage.Text("再検出 / 現在値を更新"),async()=>{await Refresh();});Button(settings,UiLanguage.Text("接続一覧を表示"),()=>{MessageBox.Show(inventory,UiLanguage.Text("現在の接続（読み取り専用）"));return Task.FromResult(0);});
  Button(settings,UiLanguage.Text("ログフォルダーを開く"),()=>{
   Directory.CreateDirectory(Store.Dir);
   string explorer=Path.Combine(Directory.GetParent(Environment.SystemDirectory).FullName,"explorer.exe");
   using(var opened=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(explorer,"\""+Store.Dir+"\""){UseShellExecute=false})){}
   return Task.FromResult(0);
  });
  Button(settings,UiLanguage.Text("アプリを終了"),async()=>await Quit());
  Theme();
  if(preview){
   debounce=new DispatcherTimer();
   ShowConnection(new XElement("monitor",new XAttribute("gdi","SAMPLE"),new XAttribute("serial",""),
    new XAttribute("width",3440),new XAttribute("height",1440),new XAttribute("color","SDR · 120 Hz")));
   ShowBrightness(35);
   slider.IsEnabled=sleep.IsEnabled=true;
   proofText.Text=UiLanguage.Text("安全確認済み · 保存したテスト結果を使用中");
   saverText.Text=UiLanguage.Text("スクリーンセーバー: 停止中");
   message.Text=UiLanguage.Japanese?"画面例（サンプルデータ）":"Example with sample data";
   return;
  }
  trayIcon=AppIcon.Tray();
  tray=new Forms.NotifyIcon{Icon=trayIcon,Text="AlienNap · AW3426DW",Visible=true};tray.MouseClick+=(s,e)=>{if(e.Button==Forms.MouseButtons.Left)Dispatcher.Invoke(()=>ShowPanel());};
  tray.BalloonTipClicked+=(s,e)=>Dispatcher.BeginInvoke(new Action(ShowPanel));
  var menu=new Forms.ContextMenuStrip();menu.Items.Add(UiLanguage.Text("輝度パネル"),null,(s,e)=>Dispatcher.Invoke(()=>ShowPanel()));menu.Items.Add(UiLanguage.Text("復帰"),null,async(s,e)=>await Dispatcher.InvokeAsync(async()=>await Wake()).Task.Unwrap());menu.Items.Add(UiLanguage.Text("終了"),null,async(s,e)=>await Dispatcher.InvokeAsync(async()=>await Quit()).Task.Unwrap());tray.ContextMenuStrip=menu;
  menu.Items.Insert(1,new Forms.ToolStripMenuItem(UiLanguage.Text("履歴を表示"),null,(s,e)=>Dispatcher.Invoke(()=>ShowHistory())));
  debounce=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(400)};debounce.Tick+=async(s,e)=>{debounce.Stop();await Brightness(desiredBrightness);};
  timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};timer.Tick+=async(s,e)=>await Tick();
  var saveSize=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(450)};
  saveSize.Tick+=(s,e)=>{saveSize.Stop();Save();};
  SizeChanged+=(s,e)=>{
   if(!IsLoaded||!IsVisible||WindowState!=WindowState.Normal)return;
   windowWidth=ActualWidth;windowHeight=ActualHeight;
   saveSize.Stop();saveSize.Start();
  };
  Closed+=(s,e)=>{
   if(saveSize.IsEnabled){saveSize.Stop();Save();}
   if(monitorNotifications!=IntPtr.Zero)Native.UnregisterDeviceNotification(monitorNotifications);
   if(panelSignal!=null)panelSignal.Dispose();
   if(guardian!=null&&activeSleep==null&&!guardian.WaitingForExit){guardian.Dispose();guardian=null;}
   if(controlPipe!=null)controlPipe.Dispose();
   if(manualSaver!=null)manualSaver.Dispose();
   if(displayPowerNotification!=IntPtr.Zero)DisplayPowerEvents.UnregisterPowerSettingNotification(displayPowerNotification);
  };
  SourceInitialized+=(s,e)=>{
   var h=new WindowInteropHelper(this).Handle;
   HwndSource.FromHwnd(h).AddHook(Hook);
   monitorNotifications=Native.WatchMonitors(h);
   displayPowerNotification=DisplayPowerEvents.Watch(h);
   if(displayPowerNotification==IntPtr.Zero)Store.Log(UiLanguage.Text("表示電源の通知を登録できません。"));
   if(monitorNotifications==IntPtr.Zero)Store.Log(UiLanguage.Text("モニターのデバイス通知を登録できません: ")+System.Runtime.InteropServices.Marshal.GetLastWin32Error());
   try{DwmSetWindowAttribute(h,33,ref round,4);}catch{}
   Theme();
  };
  Closing+=(s,e)=>{if(!quitting){e.Cancel=true;Hide();}};
  Loaded+=async(s,e)=>{
   if(launchedHidden)Hide();
   if(!LocalBoundary.CanSwitchOff&&!sleeping)PauseNap(UiLanguage.Text("Windowsがロック中またはセッション離脱中のため消灯を保留しています。"));
   if(health.Phase==null)health.Begin("起動");
   if(settingsLoadError!=null){
    Store.Log(UiLanguage.Text("設定の読み取り失敗: ")+Store.FormatException(settingsLoadError));
    Notify(AlertKind.Settings,UiLanguage.Text("設定を読み込めません"),UiLanguage.Text("設定をバックアップから復元し、AlienNapを起動し直してください。"));
   }
   if(migrateProofs&&!sleeping)Save();
   if(incompatibleProof||desiredNap&&proofs.Count==0&&savedStopReason.Length>0)
    Notify(AlertKind.Proof,UiLanguage.Text("安全確認テストが必要です"),savedStopReason);
   if(sleeping){
    SetDisplayState(DisplayState.Paused);
    bool valid=Worker.ValidIdentity(sleepIdentity);
    PauseNap(recoveryNotice);
    connection.Text=valid?UiLanguage.Text("AW3426DW · 記録された機器の復帰待ち"):UiLanguage.Text("AW3426DW · 未復帰記録を確認してください");
    if(valid)QueueWake(true);
    else{
     Store.Log(recoveryNotice);
     Notify(AlertKind.Record,UiLanguage.Text("未復帰記録を確認してください"),unreadableRecord?UiLanguage.Text("自動再試行後も読めない場合は、ファイルの使用状況を確認して「復帰」で再試行してください。"):UiLanguage.Text("モニターを目視で確認し、「未復帰の記録を解除…」から対応してください。"));
     await Refresh();
    }
   }else await Refresh();
   StartPanelSignal();
   timer.Start();
   manualSaver=new ManualSaver(Dispatcher,Store.Log);
   try{
    controlPipe=new ControlPipe(ControlPipe.Name,(command,id,deadline,cancel)=>Dispatcher.InvokeAsync(()=>RunControl(command,id,deadline,cancel)).Task.Unwrap(),Store.Log);
    ListenForControl();
   }catch(Exception error){Store.Log(UiLanguage.Text("CLIを初期化できません: ")+Store.FormatException(error));}
  };
  Application.Current.SessionEnding+=OnSessionEnding;
  SystemEvents.PowerModeChanged+=PowerChanged;SystemEvents.DisplaySettingsChanged+=DisplayChanged;SystemEvents.SessionSwitch+=SessionChanged;
 }
 async void ListenForControl(){await controlPipe.Listen();}
 void StartPanelSignal(){
  try{
   panelSignal=new FileSystemWatcher(Store.Dir,"show-panel"){NotifyFilter=NotifyFilters.FileName|NotifyFilters.LastWrite};
   panelSignal.Created+=(s,e)=>Dispatcher.BeginInvoke(new Action(ShowSignaledPanel));
   panelSignal.Changed+=(s,e)=>Dispatcher.BeginInvoke(new Action(ShowSignaledPanel));
   panelSignal.Error+=(s,e)=>Dispatcher.BeginInvoke(new Action(ShowSignaledPanel));
   panelSignal.EnableRaisingEvents=true;
   ShowSignaledPanel();
  }catch(Exception e){
   if(panelSignal!=null){panelSignal.Dispose();panelSignal=null;}
   Store.Log(UiLanguage.Text("パネル表示通知: ")+Store.FormatException(e));
  }
 }
 void ShowSignaledPanel(){
  if(quitting||quitRequested||sessionEnding)return;
  var path=Path.Combine(Store.Dir,"show-panel");
  if(!File.Exists(path))return;
  try{File.Delete(path);}catch(IOException e){Store.Log(UiLanguage.Text("パネル表示通知: ")+Store.FormatException(e));}
  catch(UnauthorizedAccessException e){Store.Log(UiLanguage.Text("パネル表示通知: ")+Store.FormatException(e));}
  ShowPanel();
 }
 int round=2;[System.Runtime.InteropServices.DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr h,int attr,ref int val,int size);
 IntPtr Hook(IntPtr h,int msg,IntPtr w,IntPtr l,ref bool handled){
  // WM_DISPLAYCHANGE and SystemEvents share a single quiet period.
  if(msg==0x7E||msg==0x219&&Native.IsMonitorNotification(w.ToInt32(),l))ReceiveDisplayChange();
  if(msg==0x218){
   int code=w.ToInt32();
   if(code==0x8013&&DisplayPowerEvents.IsDisplayOn(l)){
    if(sleeping&&!testing&&!sessionEnding&&!quitting&&displayReadRetry.Begin(recoveryClock.Elapsed))
     Store.Log(UiLanguage.Text("電源イベント: 表示On通知 · 未復帰記録の機器を読み取りで確認"));
   }
   if(code==4||code==6||code==7||code==18)
    QueueEnvironmentChange(()=>HandlePowerSignal(code==4,"WM_POWERBROADCAST 0x"+code.ToString("X")));
  }
  if(msg==0x16&&w==IntPtr.Zero&&sessionEnding){
   sessionEnding=false;
   Client.SetSessionEnding(false);
   if(sleeping)QueueWake(true);
   ScheduleRefresh();
  }
  return IntPtr.Zero;
 }
 void CancelPendingSleep(bool automaticOnly=false){
  var pending=activeSleep;
  if(pending==null)return;
  if(automaticOnly&&!activeSleepAutomatic)return;
  pending.Cancel();
 }
 void OnSessionEnding(object s,SessionEndingCancelEventArgs e){
  if(e.Cancel||sessionEnding)return;
  sessionEnding=true;
  CancelPendingSleep();
  postWakeBrightness.Clear();
  sessionVersion++;
  Client.SetSessionEnding(true);
  if((sleeping||testing)&&!cleanup.Waiting)Client.WakeBeforeSessionEnd(sleepIdentity,2500,pendingRequestId);
 }
 void PowerChanged(object s,PowerModeChangedEventArgs e){
  if(e.Mode==PowerModes.Suspend||e.Mode==PowerModes.Resume)
   QueueEnvironmentChange(()=>HandlePowerSignal(e.Mode==PowerModes.Suspend,"SystemEvents "+e.Mode));
 }
 bool ApplyPowerSignal(bool suspend,TimeSpan now,bool inferred){
  bool accepted=suspend?powerSignals.Suspend():powerSignals.Resume(now,inferred);
  if(!accepted)return false;
  if(!inferred)deferredGap=false;
  // Never count suspend or a suspected timer gap towards a new Off.
  // Recovery and same-saver holds are independent of this countdown.
  saverSince=null;
  suspended=powerSignals.Suspended;
  if(suspend)CancelPendingSleep();
  else if(sleeping&&powerSignals.ResumeConfirmed){holdUntilSaverStops=true;resumeWakePending=true;}
  return true;
 }
 void HandlePowerSignal(bool suspend,string source,bool inferred=false){
  if(quitting||sessionEnding)return;
  bool accepted=ApplyPowerSignal(suspend,recoveryClock.Elapsed,inferred);
  Store.Log("電源イベント: "+source+" · "+(accepted?UiLanguage.Text("受理"):UiLanguage.Text("重複"))+UiLanguage.Text(" · 保留記録=")+sleeping+UiLanguage.Text(" 通信中=")+busy+UiLanguage.Text(" タイマー=")+timer.IsEnabled);
  if(!accepted)return;
  postWakeBrightness.Clear();
  if(suspend){
   InvalidateDisplay();
   PauseNap(UiLanguage.Text("PCの復帰後に接続を確認します。"));
   return;
  }
  health.Begin("PC復帰");
  detection.CancelRetry();
  proofTargetChange.Reset();
  ScheduleRefresh();
 }
  void DisplayChanged(object s,EventArgs e){ReceiveDisplayChange();}
  void ReceiveDisplayChange(){
   displayChanges.Receive(()=>CancelPendingSleep(),()=>Dispatcher.BeginInvoke(new Action(DisplayTopologyChanged)));
  }
 void DisplayTopologyChanged(){
   try{
    DisplayLog("notification");
    if(sleeping&&recovery.Exhausted)QueueWake(true);
    ScheduleRefresh();
   }finally{displayChanges.Processed();}
 }
 void SessionChanged(object s,SessionSwitchEventArgs e){
  var reason=e.Reason;
  if(reason==SessionSwitchReason.SessionLock||reason==SessionSwitchReason.ConsoleDisconnect)CancelPendingSleep();
  if(reason==SessionSwitchReason.SessionLock||reason==SessionSwitchReason.SessionUnlock||
     reason==SessionSwitchReason.ConsoleDisconnect||reason==SessionSwitchReason.ConsoleConnect){
   QueueEnvironmentChange(()=>HandleSessionSwitch(reason));
  }
 }
 void HandleSessionSwitch(SessionSwitchReason reason){
  if(quitting||sessionEnding)return;
  bool changed=sessionState.OnSwitch(reason);
  if(!changed)return;
  saverSince=null;
  if(reason==SessionSwitchReason.SessionLock||reason==SessionSwitchReason.ConsoleDisconnect){
   CancelPendingSleep();
   Store.Log("セッションイベント: "+reason);
   InvalidateDisplay();
   if(!sleeping&&!testing)PauseNap(UiLanguage.Text("Windowsがロック中またはセッション離脱中のため消灯を保留しています。"));
   return;
  }
  Store.Log("セッションイベント: "+reason);
  if(sessionState.SleepBlocked)return;
  if(suspended){
   HandlePowerSignal(false,UiLanguage.Text(reason==SessionSwitchReason.ConsoleConnect?"ConsoleConnect (復帰補完)":"SessionUnlock (復帰補完)"));
   return;
  }
  if(sleeping&&(owned||recovery.Exhausted||startupPending))QueueWake(true);
  ScheduleRefresh();
 }
 void ScheduleRefresh(){
  InvalidateDisplay();
  var now=recoveryClock.Elapsed;
  topologySettlesAt=now+DetectionRetry.NotificationDelay;
  detection.ScheduleNotification(now);
  if(sleeping||testing||sessionEnding)return;
  if(health.Phase==null)health.Begin("接続再確認");
  PauseNap(UiLanguage.Text("モニターの接続を再確認中です。"));
 }
 void Theme(){bool white=light!=null&&light.IsChecked==true;Background=new SolidColorBrush(white?Color.FromRgb(246,247,250):Color.FromRgb(28,30,36));Foreground=white?Brushes.Black:Brushes.White;Resources[SystemColors.ControlTextBrushKey]=Foreground;Resources[SystemColors.WindowTextBrushKey]=Foreground;Resources[SystemColors.WindowBrushKey]=Background;
  var bs=new Style(typeof(Button));bs.Setters.Add(new Setter(Control.BackgroundProperty,new SolidColorBrush(white?Color.FromRgb(225,229,238):Color.FromRgb(55,60,72))));bs.Setters.Add(new Setter(Control.ForegroundProperty,Foreground));bs.Setters.Add(new Setter(Control.BorderThicknessProperty,new Thickness(0)));bs.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(12,8,12,8)));bs.Setters.Add(new Setter(FrameworkElement.MarginProperty,new Thickness(0,4,5,4)));
  var template=new ControlTemplate(typeof(Button));var surface=new FrameworkElementFactory(typeof(Border));surface.SetValue(Border.CornerRadiusProperty,new CornerRadius(6));surface.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(Control.BackgroundProperty));var label=new FrameworkElementFactory(typeof(ContentPresenter));label.SetValue(FrameworkElement.MarginProperty,new Thickness(12,8,12,8));label.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Center);surface.AppendChild(label);template.VisualTree=surface;bs.Setters.Add(new Setter(Control.TemplateProperty,template));
  var hover=new Trigger{Property=UIElement.IsMouseOverProperty,Value=true};hover.Setters.Add(new Setter(Control.BackgroundProperty,new SolidColorBrush(white?Color.FromRgb(193,220,235):Color.FromRgb(63,91,112))));bs.Triggers.Add(hover);var disabled=new Trigger{Property=UIElement.IsEnabledProperty,Value=false};disabled.Setters.Add(new Setter(UIElement.OpacityProperty,.4));bs.Triggers.Add(disabled);Resources[typeof(Button)]=bs;
  if(IsInitialized){try{int dark=white?0:1;DwmSetWindowAttribute(new WindowInteropHelper(this).Handle,20,ref dark,4);}catch{}}
 }
 TextBlock Text(StackPanel p,string text,double size=13){var t=new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap,FontSize=size,Margin=new Thickness(0,3,0,3)};p.Children.Add(t);return t;}
 static TextBlock Caption(string text){return new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap,TextAlignment=TextAlignment.Center};}
 Button Button(System.Windows.Controls.Panel p,string text,Func<Task> action){var b=new Button{Content=Caption(text),HorizontalAlignment=HorizontalAlignment.Stretch};b.Click+=async(s,e)=>{try{await action();}catch(Exception ex){Error(ex);}};p.Children.Add(b);return b;}
 internal FrameworkElement PreviewContent(bool showSettings){
  settings.Visibility=showSettings?Visibility.Visible:Visibility.Collapsed;
  return (FrameworkElement)Content;
 }
 double ReadWindowSize(string attribute,double fallback,double minimum){
  double value;
  if(!double.TryParse((string)config.Attribute(attribute),NumberStyles.Float,CultureInfo.InvariantCulture,out value)||double.IsNaN(value)||value<minimum||value>10000)return fallback;
  return value;
 }
 static bool TryPreset(string text,out int value){return int.TryParse(text,out value)&&value>=0&&value<=100;}
 string SavedDelayText {get{return (string)config.Attribute("delay")??"0";}}
 static bool TryDelay(string text,out int value){
  return int.TryParse(text,NumberStyles.Integer,CultureInfo.InvariantCulture,out value)&&value>=0&&value<=86400;
 }
 void ShowDelayError(bool invalid){
  delayError.Text=invalid?UiLanguage.Text("0〜86400の整数を入力してください。待機時間は変更されていません。"):"";
  delayError.Visibility=invalid?Visibility.Visible:Visibility.Collapsed;
 }
 void CommitDelay(){
  if(!editingDelay)return;
  int seconds;
  bool valid=TryDelay(delay.Text,out seconds);
  try{
   if(valid)WriteSettings(presetValues,newDelay:seconds);
  }catch(Exception error){SettingsError(error);}
  finally{
   delay.Text=SavedDelayText;
   editingDelay=false;
   ShowDelayError(!valid);
  }
 }
 void WriteSettings(int[] values,ProofProfiles changedProofs=null,int? newDelay=null){
  if(settingsLoadError!=null)throw new IOException(UiLanguage.Text("読み込めなかった settings.xml を保持しています。設定を復元して起動し直してください。"));
  // Resizing or saving another preference must never commit a draft.
  var updated=new XElement(config);
  if(newDelay.HasValue)updated.SetAttributeValue("delay",newDelay.Value);
  updated.SetAttributeValue("nap",desiredNap);
  if(!incompatibleProof||proofSavePending||changedProofs!=null)(changedProofs??proofs).Write(updated);
  updated.SetAttributeValue("notifications",notificationsEnabled);
  updated.SetAttributeValue("language",languageSelection);
  updated.SetAttributeValue("napStopReason",savedStopReason.Length==0?null:savedStopReason);
  updated.SetAttributeValue("light",light.IsChecked==true);
  updated.SetAttributeValue("width",windowWidth);
  updated.SetAttributeValue("height",windowHeight);
  for(int i=0;i<values.Length;i++)updated.SetAttributeValue("preset"+(i+1),values[i]);
  if(!previewOnly)Store.Save(updated,proofSavePending||migrateProofs||changedProofs!=null);
  config=updated;
  if(changedProofs!=null)proofs=changedProofs;
  if(changedProofs!=null||proofSavePending)archive.Prune(proofs);
  migrateProofs=false;
  proofSavePending=false;
  UpdateProofProfiles();
  alerts.End(AlertKind.Settings);
 }
 void Save(){try{WriteSettings(presetValues);}catch(Exception e){SettingsError(e);}}
 void Error(Exception e){message.Text=e.Message;Store.Log(Store.FormatException(e));}
 void SettingsError(Exception e){
  Error(e);
  Notify(AlertKind.Settings,UiLanguage.Text("設定を保存できません"),UiLanguage.Text("settings.xml と保存先を確認し、設定を再度保存してください。"));
 }
 public void ReportUnexpected(Exception e){
  Store.Log(UiLanguage.Text("アプリ処理エラー: ")+Store.FormatException(e));
  if(message!=null)message.Text=e.Message;
  Notify(AlertKind.Startup,UiLanguage.Text("AlienNapの処理に失敗しました"),UiLanguage.Text("AlienNapを開いて状態を確認してください。繰り返す場合は app.log を確認してください。"));
 }
 void Notify(AlertKind kind,string title,string action){
  if(tray==null||quitting||sessionEnding||!alerts.Begin(kind,notificationsEnabled))return;
  try{tray.ShowBalloonTip(10000,"AlienNap · "+title,action,Forms.ToolTipIcon.None);}
  catch(Exception e){Store.Log(UiLanguage.Text("Windows通知を表示できません: ")+Store.FormatException(e));}
 }
 void RecoveryNotice(string text){
  if(!notificationsEnabled||quitting||sessionEnding)return;
  try{tray.ShowBalloonTip(6000,UiLanguage.Text("AlienNap · 復旧しました"),text,Forms.ToolTipIcon.None);}
  catch(Exception e){Store.Log(UiLanguage.Text("Windows復旧通知を表示できません: ")+Store.FormatException(e));}
 }
 void ProbeFailed(AlertKind kind,string reason,string action,int observations=1,string logReason=null){
  if(health.Phase==null)health.Begin("接続再確認");
  int count=health.Failed(observations);
  PauseNap(reason,true);
  if((health.Phase=="起動"||health.ResumePending)&&(count==1||count==MonitorHealth.AlertAfter))
   Store.Log(health.Phase+UiLanguage.Text("の状態確認 ")+count+UiLanguage.Text("回目: ")+(logReason??reason));
  if(count<MonitorHealth.AlertAfter)return;
  string summary=health.ResumePending?UiLanguage.Text("PC復帰後に再認識できません"):
   kind==AlertKind.Connection?UiLanguage.Text("対象モニターの接続を確認できません"):kind==AlertKind.PowerNap?UiLanguage.Text("PowerNapを一時停止しました"):UiLanguage.Text("DDC/CI通信が続けて失敗しました");
  Notify(health.ResumePending?AlertKind.PcResume:kind,summary,(desiredNap?UiLanguage.Text("PowerNapは一時停止中です。"):"")+action);
 }
 void ProbeSucceeded(){
  if(health.ResumePending||health.Phase=="起動")Store.Log(health.Phase+"の状態確認: 正常");
  health.Complete();
  bool notified=alerts.End(AlertKind.PcResume)|alerts.End(AlertKind.Connection)|alerts.End(AlertKind.Communication)|alerts.End(AlertKind.PowerNap);
  if(notified)RecoveryNotice(UiLanguage.Text("AW3426DWとの接続・電源状態を再確認できました。"));
 }
 void DetectionError(Exception e){
  message.Text=e.Message;
  if(detection.ShouldLog(e.Message))Store.Log(Store.FormatException(e));
 }
 static string MaskSerial(string value){return string.IsNullOrEmpty(value)?"":value.Length<=2?"**":"***"+value.Substring(value.Length-2);}
 void ShowPanel(){Show();if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;Activate();}
 void ShowHistory(){
  if(historyWindow==null){
   historyWindow=new HistoryWindow(light.IsChecked==true);
   if(IsVisible){historyWindow.Owner=this;historyWindow.ShowInTaskbar=false;}
   historyWindow.WindowStartupLocation=IsVisible?WindowStartupLocation.CenterOwner:WindowStartupLocation.CenterScreen;
   historyWindow.Closed+=(s,e)=>historyWindow=null;
   historyWindow.Show();
  }
  if(historyWindow.WindowState==WindowState.Minimized)historyWindow.WindowState=WindowState.Normal;
  historyWindow.Activate();
 }
 void ShowProofProfiles(){
  if(profilesWindow==null){
    profilesWindow=new ProofProfilesWindow(this,ChangeProofProfiles){Owner=this};
   profilesWindow.Closed+=(s,e)=>profilesWindow=null;
   UpdateProofProfiles();
   profilesWindow.Show();
  }
  if(profilesWindow.WindowState==WindowState.Minimized)profilesWindow.WindowState=WindowState.Normal;
  profilesWindow.Activate();
 }
 void ShowObservedConfiguration(ProofConfiguration current){
  observedConfiguration=current;
  if(current==null)currentDetails=null;
  UpdateProofProfiles();
 }
 void UpdateProofProfiles(){
   if(profilesWindow!=null)ProofProfilesWindow.UpdateSafely(()=>profilesWindow.Update(proofs.Entries,observedConfiguration,displayState,archive,currentDetails),
    error=>Store.Log("profile UI update: "+Store.FormatException(error)));
 }
 async Task<bool> ChangeProofProfiles(ProofProfile selected,string name,bool clearAll){
  if(busy||testing||sleeping||cleanup.Waiting||recovery.Pending||confirmingReset||quitRequested||quitting||sessionEnding||proofSavePending)
   return false;
  var changed=clearAll?new ProofProfiles():proofs.Copy();
  if(!clearAll&&!(name==null?changed.Remove(selected):changed.Rename(selected,name)))return false;
  try{WriteSettings(presetValues,changed);}
  catch(Exception e){SettingsError(e);return false;}
  if(name==null){
   PauseNap(UiLanguage.Text("モニターの接続を再確認中です。"));
   await Refresh();
  }
  return true;
 }
 bool CanRetryDetection(){
  return !sleeping&&!cleanup.Waiting&&!sessionState.SleepBlocked&&(health.CanRetry||
    desiredNap&&proofs.Count>0&&!proofSavePending&&!pendingWriteBlocked);
 }
 void PauseNap(string reason,bool retry=false){
  verified=false;
  sleep.IsEnabled=false;
  proofText.Text=UiLanguage.Text("一時停止 · ")+reason;
  if(retry)detection.ScheduleRetry(recoveryClock.Elapsed,CanRetryDetection());
 }
 void RevokeProof(string reason,bool notify=true){
  savedStopReason=reason;
  PauseNap(reason);
  proofSavePending=true;
  if(notify){
   Store.Log(UiLanguage.Text("安全確認の取り消し: ")+reason);
   Notify(AlertKind.Proof,UiLanguage.Text("安全確認テストが必要です"),reason);
  }
 }
 // Never substitute the currently connected display for an unreadable startup record.
 bool ReadStartupRecord(string path,bool initial){
  if(initial)startupRecordPath=path;
  if(!initial&&(!startupPending||!sleeping||Worker.ValidIdentity(sleepIdentity)||cleanup.Waiting))return false;
  try{
   string id;
   var target=Store.ReadPending(path,out id);
   startupReadsLeft=0;
   if(!initial&&target==null)return false; // disappearance is not a confirmed Wake
   unreadableRecord=false;
   startupPending=sleeping=target!=null;
   sleepIdentity=target??"";
   pendingRequestId=id;
   if(!sleeping)return false;
   bool valid=Worker.ValidIdentity(target);
   recoveryNotice=valid?UiLanguage.Text("前回の復帰が未確認です。同じ機器を確認して復帰を試みます。"):
    UiLanguage.Text("未復帰記録が破損しています。対象へ書き込みできません。");
   return valid;
  }catch(Exception error){
   startupPending=sleeping=unreadableRecord=true;
   if(initial)startupReadsLeft=3;
   recoveryNotice=UiLanguage.Text("未復帰記録を読み取れません: ")+Store.FormatException(error);
   return false;
  }
 }
 void RetryStartupRecord(string path){
  if(startupReadsLeft<=0||busy||testing||suspended||sessionEnding||quitting||quitRequested||confirmingReset)return;
  startupReadsLeft--;
  if(ReadStartupRecord(path,false))QueueWake(true);
  if(startupReadsLeft==0){
   message.Text=recoveryNotice;
   PauseNap(recoveryNotice);
   if(!previewOnly)Store.Log(recoveryNotice);
  }
 }
 bool ResetMatches(string path){
  try{return Store.MatchesPending(path,sleepIdentity,pendingRequestId);}
  catch(Exception e){
   if(!previewOnly)Store.Log(UiLanguage.Text("未復帰記録を読み取れません: ")+Store.FormatException(e));
   return false;
  }
 }
 void BeginRecord(string requestId){
  try{
   Store.Pending(identity,requestId);
   SetDisplayState(DisplayState.Paused);
   ShowObservedConfiguration(null);
   pendingRequestId=requestId;
   pendingWriteBlocked=false;
   alerts.End(AlertKind.Record);
   sleepIdentity=identity;
  }catch(Exception error){
   pendingWriteBlocked=true;
   Notify(AlertKind.Record,UiLanguage.Text("未復帰記録を保存できません"),UiLanguage.Text("PowerNapは一時停止中です。保存先を確認し、「再検出 / 現在値を更新」を選んでください。"));
   throw new IOException(UiLanguage.Text("未復帰記録を保存できないため、消灯を停止しました。"),error);
  }
 }
 void FinishRecord(bool powerConfirmed){
  if(powerConfirmed)DisarmWatchGuardian();
  resumeWakePending=false;
  recovery.Clear();
  owned=false;
  startupPending=false;
  if(powerConfirmed)sleeping=false;
  cleanup.Begin();
  RetryCleanup();
 }
 void RetryCleanup(){
   var error=cleanup.Finish(()=>{if(proofSavePending)WriteSettings(presetValues);},()=>Store.ClearPending(sleepIdentity,pendingRequestId),
    ()=>{if(migrateProofs)WriteSettings(presetValues);},SettingsError);
  if(error!=null){
   recoveryNotice=(sleeping?UiLanguage.Text("未復帰記録の解除を完了できません。"):UiLanguage.Text("電源On確認済み · 未復帰記録の後処理が必要です。"));
   PauseNap(recoveryNotice);
   message.Text=error.Message;
   Store.Log(UiLanguage.Text("未復帰記録の後処理: ")+Store.FormatException(error));
   Notify(AlertKind.Record,UiLanguage.Text("未復帰記録の後処理が必要です"),UiLanguage.Text("保存先または設定ファイルを確認して、「未復帰記録の後処理を再試行」を選んでください。"));
  }else{
   if(sleeping)Store.Log("利用者が未復帰記録と安全確認を解除");
   DisarmWatchGuardian();
   sleeping=false;sleepIdentity="";pendingRequestId=null;recoveryNotice="";
   alerts.End(AlertKind.Record);
  }
  ShowPendingControl();
  test.IsEnabled=!sleeping&&!cleanup.Waiting;
 }
 void CheckProof(XElement status,bool brightnessReady=true){
  if(sleeping||cleanup.Waiting){SetDisplayState(DisplayState.Paused);PauseNap(recoveryNotice);return;}
  if(sessionState.SleepBlocked||!LocalBoundary.CanSwitchOff){
   SetDisplayState(DisplayState.Paused);
   ShowObservedConfiguration(null);
   PauseNap(UiLanguage.Text("Windowsがロック中またはセッション離脱中のため消灯を保留しています。"));
   return;
  }
  if(environmentChanges.Pending||displayChanges.Pending||recoveryClock.Elapsed<topologySettlesAt){
   SetDisplayState(DisplayState.Settling);
   PauseNap(UiLanguage.Text("モニターの接続を再確認中です。"));
   detection.ScheduleNotification(recoveryClock.Elapsed);
   return;
  }
  var current=ProofConfiguration.Read(status);
  if(current==null){
   waitingForExpectedTopology=true;
   ProbeFailed(AlertKind.Connection,UiLanguage.Text("表示構成を確認できません。"),
    UiLanguage.Text("モニターの電源とDisplayPort接続を確認し、「再検出 / 現在値を更新」を選んでください。"));
   return;
  }
  bool powerOn=PowerOn(status);
  var match=proofs.Match(current);
  waitingForExpectedTopology=proofs.Count>0&&match==null;
  if(waitingForExpectedTopology){
   if(proofTargetChange.Observe(identity,KnownProofTarget(identity),powerOn)){
    string reason=UiLanguage.Text("AW3426DWの識別情報が安全確認時と異なります。現在の機器で使用するには安全確認テストが必要です。元の接続に戻せば保存済みの結果を再利用できます。");
    health.Failed();
    PauseNap(reason,true);
    Notify(AlertKind.Proof,UiLanguage.Text("この接続では安全確認テストが必要です"),reason);
    return;
   }
   ProbeFailed(AlertKind.PowerNap,UiLanguage.Text("この表示構成の安全確認テストが必要です。"),
    UiLanguage.Text("元の接続構成に戻してください。新しい構成を使用する場合は安全確認テストを実行してください。"));
   return;
  }
  proofTargetChange.Reset();
  if(powerOn&&!brightnessReady&&postWakeBrightness.Target==identity){
   PauseNap(UiLanguage.Text("復帰済み。現在輝度を再取得しています。"));
   return;
  }
  if(!powerOn||!brightnessReady){
   ProbeFailed(AlertKind.Communication,powerOn?UiLanguage.Text("現在輝度を取得できません。通信を再確認します。"):UiLanguage.Text("モニターの電源状態を確認できません。接続を再確認します。"),
    UiLanguage.Text("モニターの電源とDisplayPort接続を確認し、「再検出 / 現在値を更新」を選んでください。"));
   return;
  }
  ProbeSucceeded();
  detection.Succeeded();
  if(settingsLoadError!=null||proofSavePending){SetDisplayState(DisplayState.Paused);PauseNap(UiLanguage.Text("設定を保存できていません。"));return;}
  // A later Off must still create its own durable record before sending any command.
  pendingWriteBlocked=false;
  if(match==null){
   PauseNap(savedStopReason.Length==0?UiLanguage.Text("安全確認テストが必要です。"):savedStopReason);
   if(desiredNap)Notify(AlertKind.Proof,UiLanguage.Text("安全確認テストが必要です"),savedStopReason.Length==0?UiLanguage.Text("画面の「安全確認テスト」を実行してください。"):savedStopReason);
   return;
  }
  alerts.End(AlertKind.Proof);
  archive.Remember(match,status,false,DateTimeOffset.UtcNow);
  proofTopology=match.Fingerprint;
  verified=true;
  sleep.IsEnabled=true;
  SetDisplayState(sleepFailedThisSaver?DisplayState.Paused:DisplayState.Ready);
  proofText.Text=sleepFailedThisSaver?UiLanguage.Text("一時停止 · 消灯に失敗しました。次回のスクリーンセーバー起動時に再試行します。"):UiLanguage.Text("安全確認済み · 保存したテスト結果を使用中");
 }
 bool KnownProofTarget(string target){
  return proofs.Entries.Any(p=>p.Target==target||p.IsLegacy&&NapPolicy.ContainsTarget(p.LegacyConnections,target));
 }
 void ShowConnection(XElement target){
  targetDisplay=(string)target.Attribute("gdi");
  connection.Text="AW3426DW · "+MaskSerial((string)target.Attribute("serial"))+UiLanguage.Text("\n接続済み · ")+(string)target.Attribute("width")+"×"+(string)target.Attribute("height")+"\n"+UiLanguage.Render((string)target.Attribute("color"));
 }
 void ShowBrightness(int? value){
  internalChange=true;
  try{
   if(value.HasValue)slider.Value=value.Value;
   percent.Text=value.HasValue?value.Value+"%":UiLanguage.Text("取得不可");
  }finally{internalChange=false;}
 }
 void RecordPostWakeBrightness(int value){
  postWakeBrightness.Clear();
  Store.Log("復帰後の輝度取得成功: "+value+"%");
 }
 Task<ControlResult> Refresh(bool background=false,bool afterWake=false,XElement initialStatus=null,string controlId=null){
  return RefreshCore(background,afterWake,initialStatus,controlId,(op,id)=>Client.Call(op,id),ms=>Task.Delay(ms));
 }
 async Task<ControlResult> RefreshCore(bool background,bool afterWake,XElement initialStatus,string controlId,
   Func<string,string,Task<XElement>> read,Func<int,Task> delayScan){
  int version=topologyVersion,session=sessionVersion,inputVersion=brightnessInputVersion;
  if(busy||testing||sleeping||recovery.Pending||!DisplayCurrent(version,session))return ControlResult.Rejected;
  if(recoveryClock.Elapsed<topologySettlesAt){
   SetDisplayState(DisplayState.Settling);
   return ControlResult.Pending;
  }
  busy=readingDisplay=true;
  bool slowRetry=background&&displayState==DisplayState.Unavailable;
  if(!background)slider.IsEnabled=false;
  string previousIdentity=identity;
  SetDisplayState(DisplayState.Reading);
  try{
   Func<bool> current=()=>DisplayCurrent(version,session)&&!recovery.Pending&&!sleeping;
   var snapshot=await DisplaySampling.Stable(initialStatus,observedConfiguration,
    async ()=>{
     var scan=await read("scan","");
     // Explicit Wake is independent of proof eligibility, including missing routes.
     if(current()&&wakeAfterDetection)RequestDetectedWake(scan);
     return scan;
    },delayScan,current,SampleReport,slowRetry);
   if(!AcceptDisplay(version,session)||recovery.Pending||sleeping)return ControlResult.Rejected;
   if(snapshot==null)return DisplayUnavailable("no stable snapshot");
   var configuration=ProofConfiguration.Read(snapshot);
   string next=configuration.Target;
   detectingTarget=next;
   bool skipDdc=background&&waitingForExpectedTopology&&next==previousIdentity&&CanRetryDetection()&&KnownProofTarget(next)&&
    proofs.Match(configuration)==null;
   if(wakeAfterDetection&&RequestDetectedWake(snapshot))return ControlResult.Pending;
   bool matched=proofs.Match(configuration)!=null;
   SetDisplayState(matched?DisplayState.Checking:DisplayState.Mismatch);
   var status=snapshot;
   if(!skipDdc&&snapshot.Element("power")==null)
    status=await read("status",next);
   if(!AcceptDisplay(version,session)||recovery.Pending||sleeping)return ControlResult.Rejected;
   if(!DisplaySampling.Same(configuration,status)){
    if(ProofConfiguration.Read(status)==null)DisplayLog("status "+DisplayModes.Describe(status));
    return DisplayUnavailable("scan/status changed");
   }
   // Commit a single generation only after the last await. No earlier snapshot may update controls.
   if(!AcceptDisplay(version,session))return ControlResult.Rejected;
   // A manual Wake can arrive while the initial status read still owns the UI operation.
   if(wakeAfterDetection&&RequestDetectedWake(status))return ControlResult.Pending;
   ObserveStable(configuration,status);
   var t=status.Elements("monitor").Single(m=>(string)m.Attribute("target")=="true");
   inventory=string.Join(Environment.NewLine+Environment.NewLine,status.Elements("monitor").Select(x=>(string)x.Attribute("model")+" "+MaskSerial((string)x.Attribute("serial"))+"\n"+(string)x.Attribute("width")+"×"+(string)x.Attribute("height")+" · "+UiLanguage.Render((string)x.Attribute("color"))));
   identity=next;
   if(postWakeBrightness.Target!=null&&postWakeBrightness.Target!=identity)postWakeBrightness.Clear();
   if(identity!=previousIdentity){pendingBrightness=null;debounce.Stop();inputVersion=brightnessInputVersion;}
   bool sdr=((string)t.Attribute("color")).StartsWith("SDR");
   if(!sdr){slider.IsEnabled=false;pendingBrightness=null;debounce.Stop();}
   ShowConnection(t);
   if(skipDdc){
    test.IsEnabled=!cleanup.Waiting;
    CheckProof(status);
    return ControlResult.Rejected;
   }
   int value;
   bool ok=PostWakeBrightness.TryRead(status,out value);
   bool editing=inputVersion!=brightnessInputVersion||debounce.IsEnabled||slider.IsMouseCaptureWithin||pendingBrightness!=null;
   if(!background||!editing){
    ShowBrightness(ok?(int?)value:null);
   }
   if(postWakeBrightness.Target==identity){
    if(ok)RecordPostWakeBrightness(value);
    else if(afterWake)Store.Log(UiLanguage.Text("復帰後の初回輝度取得: ")+PostWakeBrightness.FailureDetail(status));
   }
   slider.IsEnabled=sdr&&!sleeping&&(ok||background&&identity==previousIdentity&&slider.IsEnabled);
   test.IsEnabled=!cleanup.Waiting;
   wake.IsEnabled=true;
   if(!cleanup.Waiting)message.Text=slider.IsEnabled?UiLanguage.Text("VCP 0x10 · ハードウェア輝度"):UiLanguage.Text("HDR有効・状態不明・通信不可のため輝度変更を停止中。");
   CheckProof(status,!sdr||ok);
   if(controlId!=null)LogControlSnapshot(controlId,status);
   var power=status.Element("power");
   bool known=power!=null&&(bool?)power.Attribute("ok")==true;
   return known&&(!PowerOn(status)||ok)?ControlResult.Completed:ControlResult.Failed;
  }catch(Exception ex){
   if(!AcceptDisplay(version,session)||sleeping||recovery.Pending)return ControlResult.Rejected;
   postWakeBrightness.Clear();
   if(displayState!=DisplayState.Checking){
    ShowObservedConfiguration(null);
    SetDisplayState(DisplayState.Unavailable);
   }
   slider.IsEnabled=false;
   connection.Text=UiLanguage.Text("接続またはDDC通信を確認してください");
   test.IsEnabled=false;
   proofTargetChange.Reset();
   if(!sleeping&&!cleanup.Waiting&&!suspended&&version==topologyVersion){
    var ddc=ex as DdcException;
    bool connectionFailure=ddc!=null&&(ddc.Failure==DdcFailure.IdentityMismatch||ddc.Failure==DdcFailure.TargetUnavailable);
    ProbeFailed(connectionFailure?AlertKind.Connection:AlertKind.Communication,ex.Message,
     UiLanguage.Text("AW3426DWの電源とDisplayPort接続を確認し、「再検出 / 現在値を更新」を選んでください。"),logReason:Store.FormatException(ex));
   }
   if(background)DetectionError(ex);else Error(ex);
   return ControlResult.Failed;
  }finally{busy=readingDisplay=false;detectingTarget=null;}
  }
 async Task<ControlResult> Brightness(int value,int deadline=0){
  if(testing||sleeping||suspended||sessionEnding||quitRequested||identity.Length==0)return ControlResult.Rejected;
  if(busy||recovery.Pending){pendingBrightness=value;return ControlResult.Pending;}
  pendingBrightness=null;
  int version=topologyVersion,session=sessionVersion,input=brightnessInputVersion;
  if(!DisplayCurrent(version,session)||!slider.IsEnabled)return ControlResult.Rejected;
  busy=true;
  try{
   var written=await Client.Call("brightness",identity,value,deadline:deadline);
   if(!AcceptDisplay(version,session))return ControlResult.Rejected;
   Store.Log("brightness="+value);
   var status=await Client.Call("status",identity);
   if(!AcceptDisplay(version,session))return ControlResult.Rejected;
   if(!DisplaySampling.Same(observedConfiguration,status)||!DisplaySampling.Same(observedConfiguration,written)){
    ScheduleRefresh();
    return ControlResult.Rejected;
   }
   int actual;
   if(!PostWakeBrightness.TryRead(status,out actual))throw new IOException(UiLanguage.Text("変更後の輝度を取得できません"));
   if(input==brightnessInputVersion)ShowBrightness(actual);
   if((uint?)status.Element("brightness").Attribute("current")!=(uint?)written.Attribute("written"))
    throw new IOException(UiLanguage.Text("輝度の読み戻し値が送信値と一致しません。現在値: ")+actual+"%");
   message.Text=UiLanguage.Text("輝度を更新しました。");
   return ControlResult.Completed;
  }catch(Exception e){if(AcceptDisplay(version,session))Error(e);return ControlResult.Failed;}
  finally{busy=false;}
 }
 async Task Verify(){
  await WaitForDisarmedGuardian(1500);
   if(busy||testing||sleeping||cleanup.Waiting||recovery.Pending||sessionEnding||quitRequested||sessionState.SleepBlocked||!LocalBoundary.CanSwitchOff||identity.Length==0||environmentChanges.Pending||displayChanges.Pending||recoveryClock.Elapsed<topologySettlesAt||GuardianOutstanding())return;
  if(MessageBox.Show(UiLanguage.Text("AW3426DWだけにD6=04を送り、約10秒後に独立した復帰監視からD6=01を送信します。04はこのモニターが申告するOff値で、スタンバイ02は未対応です。\n\n消灯・復帰を確認し、ディスプレイの配置を目視確認してください。ピクセルリフレッシュ実行中はテストしないでください。\n\n復帰しない場合: モニターの電源ボタンを操作し、必要に応じDPを挿し直してください。最後の手段でACを入れ直してください。\n\nテストを開始しますか？"),UiLanguage.Text("手動電源テスト"),MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
   if(busy||testing||sleeping||cleanup.Waiting||recovery.Pending||sessionEnding||quitRequested||suspended||sessionState.SleepBlocked||!LocalBoundary.CanSwitchOff||environmentChanges.Pending||displayChanges.Pending||recoveryClock.Elapsed<topologySettlesAt||GuardianOutstanding())return;
  postWakeBrightness.Clear();
  var cancel=new SleepCancellation();
  activeSleep=cancel;
  testing=true;bool recorded=false,powerConfirmed=false,sleepStarted=false;int session=sessionVersion;PauseNap(UiLanguage.Text("安全確認テスト中です。"));test.IsEnabled=false;slider.IsEnabled=false;
  try{
   int version=topologyVersion;
   var before=await Client.Call("status",identity);
   CheckTestSession(session);
    if(!PowerOn(before)||suspended||cancel.Canceled||environmentChanges.Pending||displayChanges.Pending||version!=topologyVersion)
    throw new IOException(UiLanguage.Text("電源Onを確認できません。"));
   var configuration=ProofConfiguration.Read(before);
   if(configuration==null||configuration.Target!=identity||!DisplaySampling.Same(observedConfiguration,before)){
    ScheduleRefresh();
    throw new IOException(UiLanguage.Text("表示構成を確認できません。"));
   }
   if(!proofs.CanConfirm(configuration))
    throw new IOException(UiLanguage.Text("安全確認済みの構成が上限に達しました。保存済みの構成を削除してください。"));
   var previousProof=proofs.ForTest(configuration);
   BeginRecord(cancel.Token);recorded=true;powerConfirmed=true;
   guardian=TestGuardian.Start(identity,token:cancel.Token);
   if(!await guardian.WaitUntilReady(4000))throw new IOException(UiLanguage.Text("独立復帰監視から準備完了の応答がありません。"));
   CheckTestSession(session);
    if(cancel.Canceled||suspended||environmentChanges.Pending||displayChanges.Pending||version!=topologyVersion||sessionState.SleepBlocked||!LocalBoundary.CanSwitchOff)
    throw new IOException(UiLanguage.Text("消灯前に表示構成またはPCの状態が変わりました。"));
    if(previousProof!=null&&!previousProof.RequiresConfirmation)proofs.Remove(previousProof);
   RevokeProof(UiLanguage.Text("安全確認テストが未完了です。"),false);
   try{WriteSettings(presetValues);}catch(Exception error){SettingsError(error);throw;}
   powerConfirmed=false;
   sleepStarted=true;
   message.Text=UiLanguage.Text("テスト中 · 独立復帰監視が消灯後に復帰を確認します…");
   try{await Client.Call("sleep",identity,guardian.SleepDeadline,6000,requestId:cancel.Token,proof:configuration.Fingerprint);}
   catch(DdcException error){
    if(error.Failure==DdcFailure.Canceled){startupPending=true;guardian.AbortBeforeSleep();}
    throw;
   }
   finally{guardian.SleepFinished();}
   int? guardianResult=await guardian.WaitForExit(39000);
   if(!guardianResult.HasValue)throw new IOException(UiLanguage.Text("独立復帰監視が時間内に終了しませんでした。"));
   if(guardianResult.Value!=0)throw new IOException(UiLanguage.Text("独立復帰監視で電源Onを確認できませんでした。終了コード: ")+guardianResult.Value);
   var target=sleepIdentity;
   Action checkRecoveryContext=()=>{
    CheckTestSession(session);
     if(cancel.Canceled||environmentChanges.Pending||displayChanges.Pending||version!=topologyVersion||suspended||sessionState.SleepBlocked||!LocalBoundary.CanSwitchOff)
     throw new IOException(UiLanguage.Text("復帰状態または表示構成が一致しません。PowerNapは無効です。"));
   };
   var after=await RecoveryPolicy.ConfirmTestWake(Client.Topology(before),checkRecoveryContext,
    timeout=>Client.Call("status",target,timeout:timeout),()=>powerConfirmed=true,Store.Log);
   var capturedAt=DateTimeOffset.UtcNow;
   var confirmed=ProofConfiguration.Read(after);
   if(confirmed==null||!confirmed.Matches(configuration.Fingerprint,target))
    throw new IOException(UiLanguage.Text("復帰状態または表示構成が一致しません。PowerNapは無効です。"));
   bool accepted=MessageBox.Show(UiLanguage.Text("AW3426DWだけが消灯し、自動で表示が戻りましたか？\n他の画面、ウィンドウ配置、表示設定も維持されましたか？\n\nいずれか不明な場合は「いいえ」を選んでください。"),UiLanguage.Text("実機での復帰確認"),MessageBoxButton.YesNo)==MessageBoxResult.Yes;
   CheckTestSession(session);
   if(accepted){
    checkRecoveryContext();
    var verifiedAt=DateTimeOffset.UtcNow;
    proofs.Confirm(confirmed,verifiedAt,previousProof==null?"":previousProof.Name);
    archive.Remember(proofs.Match(confirmed),after,true,capturedAt);
    savedStopReason="";
    proofSavePending=true;
    alerts.End(AlertKind.Proof);
    Store.Log("手動復帰確認成功");
    }else RevokeProof(UiLanguage.Text("安全確認テストで正常な消灯・復帰・配置維持を確認できませんでした。テストをやり直してください。"));
  }catch(Exception e){
   bool interrupted=e is SessionSleepInterruptedException||session!=sessionVersion;
   if(sleepStarted||proofSavePending)RevokeProof(interrupted?UiLanguage.Text("Windowsのセッション終了でテストが中断されました。安全確認テストをやり直してください。"):UiLanguage.Text("安全確認テストに失敗しました。復帰後にテストをやり直してください。"));
   if(interrupted){message.Text=UiLanguage.Text("Windowsのセッション終了でテストを中断しました。");Store.Log(message.Text);}
   else Error(e);
  }finally{
   if(guardian!=null&&!sleepStarted)guardian.AbortBeforeSleep();
   activeSleep=null;
   cancel.Dispose();
   testing=false;
   GuardianOutstanding();
  }
  if(recorded&&powerConfirmed)FinishRecord(true);
  else if(recorded){
   sleeping=true;
   recoveryNotice=UiLanguage.Text("安全確認テスト後の復帰が未確認です。");
   ShowPendingControl();
   if(proofSavePending)Save();
   QueueWake(false);
   await ProcessRecovery();
  }else test.IsEnabled=true;
  if(!quitRequested&&!recovery.Pending)await Refresh();
 }
 void CheckTestSession(int session){
  if(sessionEnding||session!=sessionVersion)throw new SessionSleepInterruptedException();
 }
 bool GuardianOutstanding(){
  if(guardian==null)return false;
  if(!guardian.CanReap)return true;
  guardian.Dispose();
  guardian=null;
  return false;
 }
 bool TestGuardianOutstanding(){
  return GuardianOutstanding()&&!guardian.WatchMode;
 }
 void DisarmWatchGuardian(){
  if(guardian==null||!guardian.WatchMode)return;
  guardian.Disarm();
  GuardianOutstanding();
 }
 Task WaitForDisarmedGuardian(int timeout){
  var current=guardian;
  return current!=null&&current.Disarmed?current.WaitForExit(timeout):Task.CompletedTask;
 }
 void CheckGuardianExit(){
  // The active sleep owns the guardian across its worker awaits.
  if(RecoveryPolicy.ReapExitedGuardian(ref guardian,testing||activeSleep!=null,sleeping,sleepIdentity,recoveryClock.Elapsed,recovery,manualWakeHold))
   Store.Log(UiLanguage.Text("独立復帰監視が予期せず終了しました。"));
 }
 static bool PowerOn(XElement status){return RecoveryPolicy.ReadPower(status)==1;}
  bool CanSleepCore(){return verified&&!environmentChanges.Pending&&!displayChanges.Pending&&recoveryClock.Elapsed>=topologySettlesAt&&settingsLoadError==null&&!testing&&!sleeping&&!cleanup.Waiting&&!proofSavePending&&!pendingWriteBlocked&&!suspended&&!sessionState.SleepBlocked&&LocalBoundary.CanSwitchOff&&!sessionEnding&&!quitRequested&&!recovery.Pending&&!wakeAfterDetection;}
 bool CanSleep(){return CanSleepCore()&&!GuardianOutstanding();}
 bool PreparationRunning(SaverState state){
  if(state==SaverState.Running)return true;
  saverSince=null; // leave ownership, same-saver holds and manual grace alone
  return false;
 }
 SaverState PreparationSample(){
  bool active;
  return !ReadSaver(out active)?SaverState.Unknown:active?SaverState.Running:SaverState.Stopped;
 }
 bool StillAutomatic(SaverState sample){
  return PreparationRunning(sample)&&desiredNap&&!manualWakeHold.Blocks(recoveryClock.Elapsed,true,true);
 }
 async Task<T> WatchAutoSleep<T>(Task<T> task,SleepCancellation cancel,Func<SaverState> sample=null){
  while(!task.IsCompleted){
   if(cancel.Canceled)break;
   if(!PreparationRunning(sample==null?PreparationSample():sample())||!desiredNap||suspended||sessionState.SleepBlocked||sessionEnding||!LocalBoundary.IsConsole){
    cancel.Cancel();
    break;
   }
   await Task.WhenAny(task,Task.Delay(150));
  }
  return await task;
 }
 async Task<ControlResult> Sleep(bool automatic,int deadline=0,CancellationToken requestCancellation=default(CancellationToken)){
  await WaitForDisarmedGuardian(1500);
  if(busy||requestCancellation.IsCancellationRequested||!CanSleep()||(automatic&&(deferredGap||!saverSince.HasValue)))return ControlResult.Rejected;
  bool recover=false, canceledBeforeWrite=false, canceledAfterWrite=false;
  int startingTopology=topologyVersion;
  var sleepCancel=new SleepCancellation();
  var registration=requestCancellation.Register(sleepCancel.Cancel);
  activeSleep=sleepCancel;
  activeSleepAutomatic=automatic;
  busy=true;
  try{
   var scanTask=Client.Call("scan");
   var scan=automatic?await WatchAutoSleep(scanTask,sleepCancel):await scanTask;
   if(sleepCancel.Canceled||!CanSleep()||startingTopology!=topologyVersion||OperationDeadline.Expired(deadline))return ControlResult.Rejected;
   if(!Worker.MatchesSleepConfiguration(scan,identity,proofTopology)){
    DisplayLog("pre-off "+(ProofConfiguration.Read(scan)==null?DisplayModes.Describe(scan):"changed"));
    ScheduleRefresh();
    return ControlResult.Rejected;
   }
   if(automatic){
    if(!StillAutomatic(PreparationSample()))return ControlResult.Rejected;
   }
   var sleepGuardian=TestGuardian.StartWatch(identity,sleepCancel.Token);
   guardian=sleepGuardian;
   var readyTask=sleepGuardian.WaitUntilReady(4000);
   bool ready=automatic?await WatchAutoSleep(readyTask,sleepCancel):await readyTask;
   if(!ready)throw new IOException(UiLanguage.Text("独立復帰監視から準備完了の応答がありません。"));
   if(sleepCancel.Canceled||!CanSleepCore()||startingTopology!=topologyVersion||OperationDeadline.Expired(deadline)){
    DisarmWatchGuardian();
    return ControlResult.Rejected;
   }
   if(automatic){
    if(!StillAutomatic(PreparationSample())){
     DisarmWatchGuardian();
     return ControlResult.Rejected;
    }
   }
   displayReadRetry.Clear();
   FinishControlRefresh(ControlResult.Rejected);
   postWakeBrightness.Clear();
   BeginRecord(sleepCancel.Token);sleeping=true;owned=automatic;recoveryNotice=automatic?UiLanguage.Text("スクリーンセーバーの終了を待っています。"):UiLanguage.Text("手動スリープ中です。");ShowPendingControl();slider.IsEnabled=false;test.IsEnabled=false;
   var sleepTask=Client.Call("sleep",identity,0,6000,deadline,sleepCancel.Token,proofTopology);
   if(automatic)await WatchAutoSleep(sleepTask,sleepCancel);
   else await sleepTask;
   if(sleepCancel.Canceled||sleepGuardian.ProtectionLost||suspended||sessionState.SleepBlocked||sessionEnding||!LocalBoundary.CanSwitchOff||
      (automatic&&!PreparationRunning(PreparationSample()))){
    Store.Log("消灯送信後に取り消し条件を検出: 復帰を優先");
    canceledAfterWrite=true;
   }else{
    message.Text=automatic?UiLanguage.Text("PowerNap · スクリーンセーバー終了時に復帰します。"):UiLanguage.Text("手動スリープ中 · 復帰ボタンで戻ります。");Store.Log("sleep "+(automatic?"automatic":"manual"));
    if(automatic){automaticSleepFailures=0;alerts.End(AlertKind.PowerNapSleep);}
    return ControlResult.Completed;
   }
  }catch(Exception e){
   var ddc=e as DdcException;
   if(ddc!=null&&ddc.Failure==DdcFailure.Canceled){
    canceledBeforeWrite=true;
    Store.Log("消灯要求を送信前に取り消し");
   }else{
    if(automatic&&(sleeping||pendingWriteBlocked))sleepFailedThisSaver=true;
    if(pendingWriteBlocked&&health.Phase==null)health.Begin("接続再確認");
    PauseNap(UiLanguage.Text("消灯できませんでした。")+e.Message,true);
    if(automatic)DetectionError(e);else Error(e);
    if(automatic&&sleeping&&!(e is SessionSleepInterruptedException)){
     automaticSleepFailures=Math.Min(3,automaticSleepFailures+1);
     if(automaticSleepFailures==3)Notify(AlertKind.PowerNapSleep,UiLanguage.Text("PowerNapの消灯に繰り返し失敗しました"),UiLanguage.Text("今回の自動消灯を停止しました。モニターの状態と app.log を確認してください。"));
    }
    recover=sleeping;
   }
  }finally{
   if(!sleeping)DisarmWatchGuardian();
   if(ReferenceEquals(activeSleep,sleepCancel)){activeSleep=null;activeSleepAutomatic=false;}
   registration.Dispose();
   sleepCancel.Dispose();
   busy=false;
   if(sleeping)CheckGuardianExit();
  }
  if(canceledBeforeWrite){
   if(sleeping){
    startupPending=true; // Read back power before clearing the record, and hold off re-sleep.
    QueueWake(false,true);
    await ProcessRecovery();
   }else if(recovery.Pending){
    await ProcessRecovery();
   }
   return ControlResult.Rejected;
  }
  if(canceledAfterWrite){manualWakeHold.Begin(recoveryClock.Elapsed);QueueWake(false,true);await ProcessRecovery();return ControlResult.Rejected;}
  if(recover){QueueWake(false);await ProcessRecovery();}
  else if(recovery.Pending){await ProcessRecovery();}
  return ControlResult.Failed;
 }
 void ShowPendingControl(){
  resetPending.Content=cleanup.Waiting?UiLanguage.Text("未復帰記録の後処理を再試行"):UiLanguage.Text("未復帰の記録を解除…");
  resetPending.Visibility=sleeping||cleanup.Waiting?Visibility.Visible:Visibility.Collapsed;
 }
 void QueueWake(bool settling,bool immediate=false){
  if(sessionEnding||quitting||testing||confirmingReset||cleanup.Waiting||recoveryRunning)return;
  if(!sleeping&&!Worker.ValidIdentity(identity)){
   if(!busy||readingDisplay){
    wakeAfterDetection=true;
    requestedDisplay=detectingTarget;
    detectionWakeVersion=topologyVersion;
    detectionWakeUntil=recoveryClock.Elapsed+TimeSpan.FromSeconds(15);
   }
   return;
  }
  string target=sleeping?sleepIdentity:identity;
  if(immediate)recovery.RequestImmediate(target,recoveryClock.Elapsed);
  else recovery.Request(target,recoveryClock.Elapsed,settling);
 }
 async Task<ControlResult> Wake(){
  if(quitRequested||sessionEnding||quitting||confirmingReset)return ControlResult.Rejected;
  CancelPendingSleep();
  if(testing)return ControlResult.Rejected;
  manualWakeHold.Begin(recoveryClock.Elapsed);
  if(cleanup.Waiting){
   if(busy)return ControlResult.Rejected;
   RetryCleanup();
   await Refresh();
   return cleanup.Waiting?ControlResult.Failed:ControlResult.Completed;
  }
  if(sleeping&&!Worker.ValidIdentity(sleepIdentity)&&!ReadStartupRecord(startupRecordPath,false)){
   message.Text=recoveryNotice;
   return ControlResult.Rejected;
  }
  QueueWake(false,true);
  if(recovery.Pending)manualWakeRequested=true;
  if((recovery.Pending||wakeAfterDetection)&&busy)message.Text=UiLanguage.Text("通信の完了後に復帰を試みます。");
  if(sleeping&&!Worker.ValidIdentity(sleepIdentity))message.Text=recoveryNotice;
  if(wakeAfterDetection&&!busy)await Refresh();
  if(wakeAfterDetection){
   if(busy&&readingDisplay)return ControlResult.Pending;
   wakeAfterDetection=false;
   return ControlResult.Rejected;
  }
  if(recoveryRunning)return ControlResult.Pending;
  if(!recovery.Pending)return ControlResult.Rejected;
  return await ProcessRecovery();
 }
 async Task<ControlResult> ProcessRecovery(){
  if(!recovery.IsDue(recoveryClock.Elapsed,busy||testing||suspended||sessionState.ConsoleDisconnected||!LocalBoundary.IsConsole||sessionEnding||quitting||confirmingReset)||TestGuardianOutstanding())return ControlResult.Pending;
  busy=recoveryRunning=true;
  recovery.BeginAttempt(recoveryClock.Elapsed);
  string restoredTarget=recovery.Target;
  bool restored=false,inspect=false;
  try{
   // For an existing record, first check whether Windows has already woken the monitor.
   // Later attempts send On first so a stalled read cannot indefinitely prevent the write.
   bool checkFirst=recovery.Failures==0&&(startupPending||!sleeping);
   string operation=!sleeping?"recover-explicit":pendingRequestId==null?"recover-legacy":"recover";
   await Client.Call(operation,recovery.Target,checkFirst?1:0,6000,requestId:sleeping?pendingRequestId:null);
   restored=true;
  }catch(Exception e){
   var error=e as DdcException;
   var failure=error==null||suspended?DdcFailure.Communication:error.Failure;
   if(recovery.Failed(recoveryClock.Elapsed,failure)&&sleeping){
    Store.Log(UiLanguage.Text("電源On書き込みの連続失敗: 安全確認を保持してPowerNapを一時停止 · ")+Store.FormatException(e));
   }
   if(sleeping){
    recoveryNotice=failure==DdcFailure.IdentityMismatch?UiLanguage.Text("記録した機器と現在の機器の識別子が一致しません。"):
     failure==DdcFailure.TargetUnavailable?UiLanguage.Text("記録した機器を一意に検出できません。"):UiLanguage.Text("電源Onを確認できません。");
    recoveryNotice+=recovery.Exhausted?UiLanguage.Text(" 再試行の上限に達しました。"):UiLanguage.Text(" 時間をおいて再試行します。");
    PauseNap(recoveryNotice);
    if(startupPending)connection.Text="AW3426DW · "+recoveryNotice;
   }
   message.Text=e.Message;
   if(recovery.Failures==1||recovery.Exhausted)Store.Log(UiLanguage.Text("復帰未確認: ")+Store.FormatException(e));
   if(recovery.Exhausted){
    manualWakeRequested=false;
    FinishControlWake(ControlResult.Failed);
    owned=false;
    inspect=true;
    if(!sleeping)PauseNap(UiLanguage.Text("モニターの電源Onを確認できません。"));
    if(!quitRequested)Notify(health.ResumePending?AlertKind.PcResume:AlertKind.Wake,
     health.ResumePending?UiLanguage.Text("PC復帰後にモニターが戻りません"):UiLanguage.Text("モニターの復帰を確認できません"),
     UiLanguage.Text("PowerNapは一時停止中です。接続と電源を確認し、「復帰」から再試行してください。"));
   }
  }finally{busy=recoveryRunning=false;}
  if(restored){
   await CompleteWake(restoredTarget,null);
   return cleanup.Waiting?ControlResult.Failed:ControlResult.Completed;
  }
  if(inspect&&!quitRequested)await Refresh();
  return recovery.Pending?ControlResult.Pending:ControlResult.Failed;
 }
 async Task CompleteWake(string target,XElement observed,bool stale=false){
  displayReadRetry.Clear();
  if(RecoveryPolicy.ShouldHoldAfterWake(observed!=null,manualWakeRequested,startupPending))manualWakeHold.Begin(recoveryClock.Elapsed);
  manualWakeRequested=false;
  message.Text=UiLanguage.Text("復帰を確認しました。");
  Store.Log(observed==null?"wake verified":"外部点灯を確認: 電源On");
  if(alerts.End(AlertKind.Wake))RecoveryNotice(UiLanguage.Text("AW3426DWの電源Onを確認しました。"));
  if(sleeping)FinishRecord(true);
  else recovery.Clear();
  FinishControlWake(cleanup.Waiting?ControlResult.Failed:ControlResult.Completed);
  FinishControlRefresh(cleanup.Waiting?ControlResult.Failed:ControlResult.Completed);
  if(!quitRequested&&!sessionEnding&&!suspended){
   postWakeBrightness.Begin(target);
   await Refresh(afterWake:true,initialStatus:stale?null:observed);
   if(postWakeBrightness.Schedule(recoveryClock.Elapsed)&&!cleanup.Waiting)
    message.Text=UiLanguage.Text("復帰を確認しました。現在輝度を再取得します。");
  }
 }
 void FinishControlWake(ControlResult result){
  if(pendingControlWake==null)return;
  Store.Log("CLI確定 "+pendingControlWake+" "+result+" wake");
  pendingControlWake=null;
 }
 void FinishControlRefresh(ControlResult result){
  if(pendingControlRefresh==null)return;
  Store.Log("CLI確定 "+pendingControlRefresh+" "+result+" refresh");
  pendingControlRefresh=null;
 }
 static void LogControlSnapshot(string id,XElement status){
  var power=status.Element("power");
  var state=power!=null&&(bool?)power.Attribute("ok")==true?(uint?)power.Attribute("current"):null;
  int brightness;
  Store.Log("CLI状態 "+id+" D6="+(state.HasValue?state.Value.ToString("X2"):UiLanguage.Text("不明"))+
   UiLanguage.Text(" 輝度=")+(PostWakeBrightness.TryRead(status,out brightness)?brightness+"%":UiLanguage.Text("取得不可")));
 }
 async Task<ControlResult> ObserveExternalWake(string controlId=null){
  if(busy||testing||suspended||sessionEnding||quitting||quitRequested||cleanup.Waiting)return ControlResult.Rejected;
  int version=topologyVersion,session=sessionVersion;
  string target=sleepIdentity;
  if(!sleeping||!Worker.ValidIdentity(target))return ControlResult.Rejected;
  XElement status;
  busy=true;
  try{status=await Client.Call("status",target,0,4000);}
  catch(DdcException e){
   if(e.Failure==DdcFailure.IdentityMismatch){
    displayReadRetry.Clear();
    Store.Log(UiLanguage.Text("外部点灯の確認を中止: 未復帰記録と機器識別子が一致しません。"));
    return ControlResult.Rejected;
   }
   return ControlResult.Failed;
  }
  catch(Exception e){Store.Log(UiLanguage.Text("外部点灯の読み取り: ")+Store.FormatException(e));return ControlResult.Failed;}
  finally{busy=false;}
  if(!sleeping||sleepIdentity!=target||sessionEnding||suspended)return ControlResult.Rejected;
  if(controlId!=null)LogControlSnapshot(controlId,status);
  var power=status.Element("power");
  if(power==null||(bool?)power.Attribute("ok")!=true)return ControlResult.Failed;
  if(!PowerOn(status))return ControlResult.Pending;
  // Power confirmation belongs to this request. Re-enumerate if its UI data is stale.
  await CompleteWake(target,status,!AcceptDisplay(version,session));
  return cleanup.Waiting?ControlResult.Failed:ControlResult.Completed;
 }
 bool ReadSaver(out bool active){
  if(manualSaver!=null&&manualSaver.Sample()){active=true;return true;}
  int running;
  bool known=Native.SystemParametersInfo(0x72,0,out running,0);
  active=known&&running!=0;
  return known;
 }
 async Task<ControlResult> SetPowerNap(bool enabled){
  if(quitting||quitRequested||sessionEnding){nap.IsChecked=desiredNap;return ControlResult.Rejected;}
  bool previous=desiredNap;
  if(!enabled)CancelPendingSleep(true);
  desiredNap=enabled;
  nap.IsChecked=enabled;
  if(previous!=enabled){
   try{WriteSettings(presetValues);}
   catch(Exception error){
    desiredNap=previous;
    nap.IsChecked=previous;
    SettingsError(error);
    return ControlResult.Failed;
   }
  }
  if(!enabled&&!health.CanRetry)detection.CancelRetry();
  if(!enabled&&owned)await Wake();
  if(enabled&&!verified&&!sleeping)await Refresh();
  return ControlResult.Completed;
 }
 async Task<ControlResult> RunControl(ControlCommand command,string id,int deadline,CancellationToken requestCancellation){
  if(OperationDeadline.Expired(deadline)||!LocalBoundary.IsConsole||quitting||quitRequested||sessionEnding||confirmingReset||suspended||testing)return ControlResult.Rejected;
  switch(command.Action){
   case ControlAction.Sleep:return await Sleep(false,deadline,requestCancellation);
   case ControlAction.Wake:
    if(pendingControlWake!=null)return ControlResult.Rejected;
    if(sleeping&&!Worker.ValidIdentity(sleepIdentity))ReadStartupRecord(startupRecordPath,false);
    if(!Worker.ValidIdentity(sleeping?sleepIdentity:identity))return ControlResult.Rejected;
    var wakeResult=await Wake();
    if(wakeResult==ControlResult.Pending)pendingControlWake=id;
    return wakeResult;
   case ControlAction.Refresh:
    if(!sleeping)return await Refresh(controlId:id);
    if(busy||pendingControlRefresh!=null||!Worker.ValidIdentity(sleepIdentity))return ControlResult.Rejected;
    var result=await ObserveExternalWake(id);
    if(result==ControlResult.Pending){
     // A readable Off result is a successful state refresh, not a wake.
     message.Text=UiLanguage.Text("モニターの電源はOnではありません。");
     displayReadRetry.Begin(recoveryClock.Elapsed.Add(TimeSpan.FromSeconds(1)));
     return ControlResult.Completed;
    }
    if(result==ControlResult.Failed&&!cleanup.Waiting){
     pendingControlRefresh=id;
     displayReadRetry.Begin(recoveryClock.Elapsed.Add(TimeSpan.FromSeconds(1)));
     return ControlResult.Pending;
    }
    return result;
   case ControlAction.Brightness:
    if(busy||recovery.Pending||!slider.IsEnabled||debounce.IsEnabled)return ControlResult.Rejected;
    return await Brightness(command.Level,deadline);
   case ControlAction.PowerNap:
    return await SetPowerNap(command.Argument=="toggle"?!desiredNap:command.Argument=="on");
   case ControlAction.Screensaver:
    if(manualSaver==null)return ControlResult.Rejected;
    return manualSaver.Start(id);
   default:return ControlResult.Invalid;
  }
 }
 async Task RetryPostWakeBrightness(){
  bool blocked=busy||testing||sleeping||suspended||sessionEnding||quitRequested||recovery.Pending||
   debounce.IsEnabled||slider.IsMouseCaptureWithin||pendingBrightness.HasValue;
  if(observedConfiguration==null||!DisplayCurrent(topologyVersion,sessionVersion)||recoveryClock.Elapsed<topologySettlesAt)return;
  if(!postWakeBrightness.Take(recoveryClock.Elapsed,blocked))return;
  string target=postWakeBrightness.Target;
  int version=topologyVersion,session=sessionVersion,inputVersion=brightnessInputVersion;
  string failure;
  busy=true;
  try{
   var result=await Client.Call(Worker.BrightnessReadCommand,target,0,4000);
   if(postWakeBrightness.Target!=target||quitRequested||sessionEnding)return;
   if(recovery.Pending){postWakeBrightness.Clear();return;}
   if(identity.Length>0&&identity!=target){postWakeBrightness.Clear();return;}
   int value;
   if(!AcceptDisplay(version,session)){postWakeBrightness.Clear();return;}
   if(!DisplaySampling.Same(observedConfiguration,result)){
    postWakeBrightness.Clear();
    ScheduleRefresh();
    return;
   }
   else if(!PostWakeBrightness.TryRead(result,out value))failure=PostWakeBrightness.FailureDetail(result);
   else{
    var monitor=result.Elements("monitor").First(x=>(string)x.Attribute("identity")==target);
    identity=target;
    ShowConnection(monitor);
    if(inputVersion==brightnessInputVersion&&!debounce.IsEnabled&&!slider.IsMouseCaptureWithin&&!pendingBrightness.HasValue)
     ShowBrightness(value);
    slider.IsEnabled=((string)monitor.Attribute("color")).StartsWith("SDR");
    RecordPostWakeBrightness(value);
    if(!cleanup.Waiting)message.Text=UiLanguage.Text("復帰後の現在輝度を取得しました。");
    if(!verified&&!cleanup.Waiting){busy=false;await Refresh(true);}
    return;
   }
  }catch(Exception e){
   if(postWakeBrightness.Target!=target||!AcceptDisplay(version,session))return;
   var error=e as DdcException;
   if(error!=null&&error.Failure==DdcFailure.IdentityMismatch){
    postWakeBrightness.Clear();
    Store.Log(UiLanguage.Text("復帰後の輝度再取得を中止: ")+Store.FormatException(error));
    if(!cleanup.Waiting)message.Text=UiLanguage.Text("復帰したモニターと現在の接続が一致しません。");
    return;
   }
   failure=Store.FormatException(e);
  }finally{busy=false;}
  int attempt=postWakeBrightness.Attempts;
  bool retry=postWakeBrightness.Schedule(recoveryClock.Elapsed);
  Store.Log(UiLanguage.Text("復帰後の輝度再取得 ")+attempt+UiLanguage.Text("回目: ")+failure);
  if(!retry&&!cleanup.Waiting){
   message.Text=UiLanguage.Text("復帰済み · 現在輝度を取得できません。「再検出 / 現在値を更新」で再試行できます。");
   ProbeFailed(AlertKind.Communication,UiLanguage.Text("復帰済みですが、輝度を取得できません。"),UiLanguage.Text("「再検出 / 現在値を更新」を選んでください。"),attempt);
  }
 }
 async Task ResetPending(){
  if(busy||testing||sessionEnding||quitRequested||confirmingReset)return;
  if(cleanup.Waiting){RetryCleanup();await Refresh();return;}
  if(!sleeping)return;
  if(unreadableRecord){
   if(ReadStartupRecord(startupRecordPath,false))QueueWake(true);
   message.Text=recoveryNotice;
   return;
  }
  confirmingReset=true;
  try{
    if(MessageBox.Show(this,UiLanguage.Text("記録されたモニターの復帰は未確認です。必要なら物理電源ボタンで復旧してください。\n\n記録を解除すると、この消灯の独立復帰監視を終了し、安全確認済みの構成をすべて削除します。再度テストするまで消灯できません。解除しますか？"),
    UiLanguage.Text("未復帰の記録を解除"),MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes||sessionEnding)return;
   if(!ResetMatches(Store.PendingPath)){
    message.Text=UiLanguage.Text("未復帰記録を確認してください");
    return;
   }
   proofs=new ProofProfiles();
   RevokeProof(UiLanguage.Text("未復帰の記録を解除しました。安全確認テストが必要です。"));
   FinishControlWake(ControlResult.Rejected);
   FinishControlRefresh(ControlResult.Rejected);
   manualWakeRequested=false;
   wakeAfterDetection=false;pendingBrightness=null;
   FinishRecord(false);
  }finally{confirmingReset=false;}
  await Refresh();
 }
 enum SaverState { Unknown, Stopped, Running }

 bool ObserveSaver(SaverState state,TimeSpan now){
  if(deferredGap||state!=SaverState.Running||suspended||sessionState.SleepBlocked||editingDelay)saverSince=null;
  else if(!saverSince.HasValue)saverSince=now;
  if(state==SaverState.Stopped){
   if(sleepFailedThisSaver&&verified&&!sleeping)SetDisplayState(DisplayState.Ready);
   if(sleepFailedThisSaver&&verified)proofText.Text=UiLanguage.Text("安全確認済み · 保存したテスト結果を使用中");
   sleepFailedThisSaver=false;
   holdUntilSaverStops=false;
  }else if(state==SaverState.Unknown&&owned){
   // QueueRequiredWake will request On. Keep this hold after recovery clears ownership.
   holdUntilSaverStops=true;
  }
  return manualWakeHold.Blocks(now,state!=SaverState.Unknown,state==SaverState.Running);
 }
 void QueueRequiredWake(SaverState state){
  if(owned&&(state!=SaverState.Running||!desiredNap))QueueWake(false);
  if(!resumeWakePending||recoveryRunning||testing||suspended)return;
  resumeWakePending=false;
  if(sleeping)QueueWake(true);
 }
 bool ShouldAutoSleep(SaverState state,bool keepOn,TimeSpan now){
  if(deferredGap||state!=SaverState.Running||suspended||sessionState.SleepBlocked||editingDelay||!saverSince.HasValue)return false;
  int seconds;
  if(!TryDelay(SavedDelayText,out seconds))return false;
  return !keepOn&&!sleepFailedThisSaver&&!holdUntilSaverStops&&
   NapPolicy.ShouldSleep(state!=SaverState.Unknown,state==SaverState.Running,desiredNap,verified,
    suspended||sessionState.SleepBlocked,sleeping,testing,busy,(now-saverSince.Value).TotalSeconds,seconds);
 }
 bool BeginTick(TimeSpan now,out bool gap){
  if(lastTick.HasValue&&now-lastTick.Value>=TimeSpan.FromSeconds(15)){
   // A prior Tick can still be awaiting a scan, guardian or Off worker.
   deferredGap=true;
   saverSince=null;
   CancelPendingSleep(true);
  }
  lastTick=now;
  gap=false;
  if(ticking||quitting||sessionEnding||quitRequested||confirmingReset)return false;
  gap=deferredGap;
  deferredGap=false;
  return true;
 }
 async Task Tick(){
  var now=recoveryClock.Elapsed;
  bool gap;
  if(!BeginTick(now,out gap))return;
  ticking=true;try{
  if(gap)HandlePowerSignal(false,UiLanguage.Text("タイマーの空白 (再確認)"),true);
   CheckGuardianExit();
  if(startupReadsLeft>0)RetryStartupRecord(startupRecordPath);
  if(wakeAfterDetection)ExpireDetectionWake(now);
  if(panelSignal==null)ShowSignaledPanel();
  bool known=false,active=false;
  if(desiredNap||owned||IsVisible||manualWakeHold.Monitoring||(manualSaver!=null&&manualSaver.LaunchPending)){
   known=ReadSaver(out active);
   bool? state=known?(bool?)active:null;
   if((desiredNap||owned)&&previousSaver!=state)Store.Log("screensaver="+(known?active.ToString():"unknown"));
   previousSaver=state;
   saverText.Text=known?(active?UiLanguage.Text("スクリーンセーバー: 実行中"):UiLanguage.Text("スクリーンセーバー: 停止中")):UiLanguage.Text("スクリーンセーバー: 取得失敗");
  }
  var sample=!known?SaverState.Unknown:active?SaverState.Running:SaverState.Stopped;
  bool keepOn=ObserveSaver(sample,now);
  if(!sleeping){displayReadRetry.Clear();FinishControlRefresh(ControlResult.Rejected);}
  if(sleeping&&Worker.ValidIdentity(sleepIdentity)&&displayReadRetry.Take(now,busy||testing||suspended||recovery.Pending||cleanup.Waiting)){
   ControlResult read=await ObserveExternalWake(pendingControlRefresh);
   if(read==ControlResult.Pending||read==ControlResult.Failed)displayReadRetry.Failed(recoveryClock.Elapsed);
   else displayReadRetry.Clear();
   if(read==ControlResult.Pending)FinishControlRefresh(ControlResult.Completed);
   else if(!displayReadRetry.Pending)FinishControlRefresh(read);
  }
  QueueRequiredWake(sample);
  if(recovery.Pending){await ProcessRecovery();return;}
  if(pendingBrightness.HasValue&&!busy&&!testing&&!sleeping){int value=pendingBrightness.Value;pendingBrightness=null;await Brightness(value);}
  if(!busy&&!testing&&!sleeping&&!suspended&&!debounce.IsEnabled&&!slider.IsMouseCaptureWithin&&detection.Take(recoveryClock.Elapsed,CanRetryDetection())){
   await Refresh(true);
   return;
  }
  if(postWakeBrightness.Target!=null)await RetryPostWakeBrightness();
  if(ShouldAutoSleep(sample,keepOn,now))await Sleep(true);
 }catch(Exception e){Error(e);}finally{ticking=false;}}
 async Task Quit(){
  if(quitRequested||quitting||sessionEnding||confirmingReset)return;
  CancelPendingSleep();
  postWakeBrightness.Clear();
  quitRequested=true;
  try{
   if(busy||testing)message.Text=UiLanguage.Text("通信またはテストの終了を待っています。");
   while((busy||testing)&&!sessionEnding)await Task.Delay(100);
   if(sessionEnding)return;
   if(cleanup.Waiting)RetryCleanup();
   else if(sleeping&&Worker.ValidIdentity(sleepIdentity)&&!suspended){
    QueueWake(false,true);
    while(recovery.Pending&&!recovery.IsDue(recoveryClock.Elapsed,false)&&!sessionEnding&&!suspended)await Task.Delay(100);
    await ProcessRecovery();
   }
   if(sessionEnding)return;
   if((sleeping||cleanup.Waiting||proofSavePending)&&!ConfirmQuit()){
    quitRequested=false;
    if(!sleeping&&!sessionEnding)await Refresh();
    return;
   }
   if(sessionEnding)return;
   quitting=true;
   if(!sleeping)DisarmWatchGuardian();
    await WaitForDisarmedGuardian(500);
   FinishControlWake(ControlResult.Rejected);
   FinishControlRefresh(ControlResult.Rejected);
   timer.Stop();debounce.Stop();
   Application.Current.SessionEnding-=OnSessionEnding;
   SystemEvents.PowerModeChanged-=PowerChanged;SystemEvents.DisplaySettingsChanged-=DisplayChanged;SystemEvents.SessionSwitch-=SessionChanged;
   tray.Dispose();trayIcon.Dispose();Application.Current.Shutdown();
  }finally{
   quitRequested=false;
  }
 }
 bool ConfirmQuit(){
   string text=sleeping?UiLanguage.Text("復帰を確認できません。記録と稼働中の復帰監視を残します。画面が戻らない場合は物理電源ボタンを使うか、AlienNapを再起動してください。終了しますか？"):
   UiLanguage.Text("電源の復帰処理とは別に、記録または設定の保存処理が残っています。このまま終了しますか？");
  var dialog=new Window{Title=UiLanguage.Text("AlienNapを終了"),Icon=AppIcon.Window,Width=420,SizeToContent=SizeToContent.Height,
   ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.Manual};
  var content=new StackPanel{Margin=new Thickness(20)};
  content.Children.Add(new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,18)});
  var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
  var yes=new Button{Content=UiLanguage.Text("終了"),MinWidth=84,Margin=new Thickness(0,0,8,0)};
  var no=new Button{Content=UiLanguage.Text("戻る"),MinWidth=84,IsDefault=true,IsCancel=true};
  yes.Click+=(s,e)=>dialog.DialogResult=true;
  buttons.Children.Add(yes);buttons.Children.Add(no);content.Children.Add(buttons);dialog.Content=content;
  var pointer=Forms.Screen.FromPoint(Forms.Control.MousePosition);
  var screens=Forms.Screen.AllScreens;
  var screen=pointer;
  if(sleeping&&(pointer.DeviceName==targetDisplay||targetDisplay.Length==0&&pointer.Primary))
   screen=screens.FirstOrDefault(x=>x.DeviceName!=pointer.DeviceName)??pointer;
  var work=screen.WorkingArea;
  dialog.SourceInitialized+=(s,e)=>{
   var source=(HwndSource)PresentationSource.FromVisual(dialog);
   var scale=source.CompositionTarget.TransformToDevice;
   int x=work.Left+Math.Max(0,(work.Width-(int)(420*scale.M11))/2);
   int y=work.Top+Math.Max(0,(work.Height-(int)(170*scale.M22))/2);
   SetWindowPos(source.Handle,IntPtr.Zero,x,y,0,0,0x15);
  };
  return dialog.ShowDialog()==true;
 }
 [System.Runtime.InteropServices.DllImport("user32.dll")]
 static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int width,int height,uint flags);
}
}






