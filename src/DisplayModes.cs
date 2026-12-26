using System;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Xml.Linq;

namespace AlienNap {
 // QueryDisplayConfig(QDC_ONLY_ACTIVE_PATHS), without the virtual-mode flags.
 // DISPLAYCONFIG_MODE_INFO has a 16 byte header and a 48 byte union.
 sealed class DisplayModes {
  internal const int ModeSize=64, PathSize=72;
  internal int SourceWidth,SourceHeight,SourceX,SourceY,SignalWidth,SignalHeight;
  internal uint RefreshN,RefreshD,SyncN,SyncD;
  internal string ColorState;
  internal string Error;

  internal string ColorLabel {
   get {
    string label=ColorState=="advanced"?"HDR / Advanced Color 有効":ColorState=="sdr"?"SDR":"HDR状態不明";
    return RefreshD==0?label:label+" · "+Math.Round((double)RefreshN/RefreshD,2).ToString(CultureInfo.InvariantCulture)+" Hz";
   }
  }
  static IntPtr Mode(IntPtr table,int count,IntPtr path,int offset,int type){
   int index=Marshal.ReadInt32(path,offset+12);
   if(table==IntPtr.Zero||index<0||index>=count||index>int.MaxValue/ModeSize)return IntPtr.Zero;
   IntPtr mode=IntPtr.Add(table,index*ModeSize);
   // Source and target can belong to different adapters. Id alone is local to one adapter.
   if(Marshal.ReadInt32(mode)!=type||Marshal.ReadInt32(mode,4)!=Marshal.ReadInt32(path,offset+8)||
      Marshal.ReadInt64(mode,8)!=Marshal.ReadInt64(path,offset))return IntPtr.Zero;
   return mode;
  }
  internal static DisplayModes Read(IntPtr table,int count,IntPtr path,string color){
   var result=new DisplayModes{ColorState=color,RefreshN=(uint)Marshal.ReadInt32(path,48),RefreshD=(uint)Marshal.ReadInt32(path,52)};
   if((Marshal.ReadInt32(path,68)&8)!=0){result.Error="virtual-path";return result;}
   var source=Mode(table,count,path,0,1);
   var signal=Mode(table,count,path,20,2);
   if(source==IntPtr.Zero)result.Error="source-mode";
   else{
    result.SourceWidth=Marshal.ReadInt32(source,16);
    result.SourceHeight=Marshal.ReadInt32(source,20);
    result.SourceX=Marshal.ReadInt32(source,28);
    result.SourceY=Marshal.ReadInt32(source,32);
   }
   if(signal==IntPtr.Zero)result.Error=result.Error??"target-mode";
   else{
    result.SyncN=(uint)Marshal.ReadInt32(signal,32);
    result.SyncD=(uint)Marshal.ReadInt32(signal,36);
    result.SignalWidth=Marshal.ReadInt32(signal,40);
    result.SignalHeight=Marshal.ReadInt32(signal,44);
   }
   return result;
  }
  internal XElement Xml(){
   return new XElement("mode",new XAttribute("colorState",ColorState),
    new XAttribute("sourceWidth",SourceWidth),new XAttribute("sourceHeight",SourceHeight),
    new XAttribute("sourceX",SourceX),new XAttribute("sourceY",SourceY),
    new XAttribute("signalWidth",SignalWidth),new XAttribute("signalHeight",SignalHeight),
    new XAttribute("refreshN",RefreshN),new XAttribute("refreshD",RefreshD),
    new XAttribute("syncN",SyncN),new XAttribute("syncD",SyncD),
    Error==null?null:new XAttribute("error",Error));
  }

  // Only numeric geometry and known failure codes enter the normal log.
  internal static string Describe(XElement snapshot){
   foreach(var row in snapshot.Elements("monitor")){
    string issue=Problem(row);
    if(issue=="gdi-source-position"||issue=="gdi-source-size"){
     var mode=row.Element("mode");
     return string.Format(CultureInfo.InvariantCulture,
      "{0} GDI={1}x{2}@{3},{4} QDC={5}x{6}@{7},{8} rotation={9}",issue,
      (int)row.Attribute("width"),(int)row.Attribute("height"),(int)row.Attribute("x"),(int)row.Attribute("y"),
      (int)mode.Attribute("sourceWidth"),(int)mode.Attribute("sourceHeight"),(int)mode.Attribute("sourceX"),
      (int)mode.Attribute("sourceY"),(int)row.Attribute("rotation"));
    }
   }
   string code=(string)snapshot.Attribute("issue");
   switch(code){
    case "source-mode":case "target-mode":case "virtual-path":case "routes":case "dpi-context":
    case "color-unavailable":case "missing-mode":case "orientation":return code;
    default:return "incomplete";
   }
  }
  internal static string Problem(XElement monitor){
   var mode=monitor.Element("mode");
   if(mode==null)return "missing-mode";
   if(mode.Attribute("error")!=null)return (string)mode.Attribute("error");
   int rotation,width,height,x,y,sw,sh,sx,sy;
   if(!int.TryParse((string)monitor.Attribute("rotation"),out rotation)||
      !int.TryParse((string)monitor.Attribute("width"),out width)||!int.TryParse((string)monitor.Attribute("height"),out height)||
      !int.TryParse((string)monitor.Attribute("x"),out x)||!int.TryParse((string)monitor.Attribute("y"),out y)||
      !int.TryParse((string)mode.Attribute("sourceWidth"),out sw)||!int.TryParse((string)mode.Attribute("sourceHeight"),out sh)||
      !int.TryParse((string)mode.Attribute("sourceX"),out sx)||!int.TryParse((string)mode.Attribute("sourceY"),out sy)||
      sw<=0||sh<=0)return "source-mode";
   int scaling;
   if(rotation<1||rotation>4||!int.TryParse((string)monitor.Attribute("scaling"),out scaling)||scaling<1||scaling>5)return "orientation";
   if(sx!=x||sy!=y)return "gdi-source-position";
   // The captured portrait path is 2560x1440 at 90 degrees, GDI 1440x2560.
   // Scaling affects target activeSize, not the desktop origin or source rectangle.
   bool portrait=rotation==2||rotation==4;
   if(width!=(portrait?sh:sw)||height!=(portrait?sw:sh))return "gdi-source-size";
   int signal;
   if(!int.TryParse((string)mode.Attribute("signalWidth"),out signal)||signal<=0||
      !int.TryParse((string)mode.Attribute("signalHeight"),out signal)||signal<=0)return "target-mode";
   string state=(string)mode.Attribute("colorState");
   if(state!="sdr"&&state!="advanced")return "color-unavailable";
   string color=(string)monitor.Attribute("color");
   if(color!=null&&(state=="sdr")!=color.StartsWith("SDR",StringComparison.Ordinal))return "color-unavailable";
   return null;
  }
 }
}
