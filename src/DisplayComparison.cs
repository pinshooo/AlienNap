using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace AlienNap {
 enum DisplayState { Reading, Settling, Unavailable, Mismatch, Checking, Ready, Paused }
 static class DisplayComparison {
  static string L(string ja,string en){return UiLanguage.Japanese?ja:en;}
  internal static string State(DisplayState state){
   switch(state){
    case DisplayState.Reading:return L("表示構成を取得中","Reading display configuration");
    case DisplayState.Settling:return L("表示構成の安定待ち","Waiting for displays to settle");
    case DisplayState.Unavailable:return L("表示情報の取得不能・不整合","Display data unavailable or inconsistent");
    case DisplayState.Mismatch:return L("保存済み構成と不一致","No matching saved configuration");
    case DisplayState.Checking:return L("保存済み構成と一致 · DDC確認待ち","Configuration matched · Waiting for DDC");
    case DisplayState.Ready:return L("安全確認済み · 利用可能","Verified · Ready");
    default:return L("消灯を保留中","Screen off paused");
   }
  }
  internal sealed class Line {
   internal string Name,Before,After,Key;
   internal bool Diagnostic,Changed,Heading;
  }
  static string Pair(XElement item,string a,string b,string separator){
   return item.Attribute(a).Value+separator+item.Attribute(b).Value;
  }
  static string Ratio(XElement item,string n,string d){
   return (string)item.Attribute(d)=="0"?L("取得不能","Unavailable"):Pair(item,n,d,"/")+" Hz";
  }
  static string Field(XElement m,string key){
   if(m==null)return "—";
   switch(key){
    case "desktop":return Pair(m,"width","height"," × ");
    case "position":return Pair(m,"x","y",", ");
    case "rotation":return (((int)m.Attribute(key)-1)*90)+"°";
    case "scaling":
     string[] names={"",L("等倍","Identity"),L("中央","Centered"),L("全画面","Stretched"),L("縦横比を維持","Aspect ratio"),L("カスタム","Custom")};
     int index;
     return int.TryParse((string)m.Attribute(key),out index)&&index>0&&index<names.Length?names[index]:"—";
    case "color":return UiLanguage.Render((string)m.Attribute("label"));
    case "route":return m.Attribute("route").Value.Substring(0,12);
    case "source":return Pair(m,"sourceWidth","sourceHeight"," × ");
    case "signal":return Pair(m,"signalWidth","signalHeight"," × ");
    case "refresh":return Ratio(m,"refreshN","refreshD");
    case "vsync":return Ratio(m,"syncN","syncD");
    default:return "—";
   }
  }
  static readonly string[] Keys={"desktop","position","color","rotation","scaling","route","source","signal","refresh","vsync"};
  static readonly string[] Japanese={"デスクトップ","座標","色状態・丸め後のHz","回転","スケーリング","接続経路（短縮）","ソース","出力信号","経路の更新頻度","信号の垂直同期"};
  static readonly string[] English={"Desktop","Position","Color / rounded Hz","Rotation","Scaling","Route (short ID)","Source","Output signal","Path refresh","Signal VSync"};
  internal static IEnumerable<Line> Compare(DisplayDetails saved,DisplayDetails current){
   var left=saved==null?new XElement[0]:saved.Screens.ToArray();
   var right=current==null?new XElement[0]:current.Screens.ToArray();
   bool compare=saved!=null&&current!=null;
   yield return new Line{Name=L("モニター台数","Displays"),Key="count",Before=saved==null?"—":left.Length.ToString(),
    After=current==null?"—":right.Length.ToString(),Changed=compare&&left.Length!=right.Length};
   int index=0;
   foreach(var id in left.Concat(right).Select(m=>(string)m.Attribute("id")).Distinct()){
    var a=left.FirstOrDefault(m=>(string)m.Attribute("id")==id);
    var b=right.FirstOrDefault(m=>(string)m.Attribute("id")==id);
    string label=(string)(a??b).Attribute("target")=="true"?"AW3426DW":L("モニター ","Display ")+(++index);
    bool missing=compare&&(a==null||b==null);
    string suffix=!missing?"":a==null?L(" · 追加"," · Added"):L(" · 切断"," · Disconnected");
    yield return new Line{Name=label+suffix,Heading=true,Changed=missing,Key=a==null?"added":"removed"};
    for(int i=0;i<Keys.Length;i++){
     string key=Keys[i],before=Field(a,key),after=Field(b,key);
     bool changed=a!=null&&b!=null&&(key=="route"?(string)a.Attribute(key)!=(string)b.Attribute(key):before!=after);
     yield return new Line{Name=L(Japanese[i],English[i]),Key=key,Before=before,After=after,Diagnostic=i>=6,Changed=changed};
    }
   }
  }
  internal static string Summary(DisplayDetails saved,DisplayDetails current){
   if(saved==null||current==null)return "details-unavailable";
   return string.Join(",",Compare(saved,current).Where(l=>l.Changed).Select(l=>l.Key).Distinct());
  }
 }
}
