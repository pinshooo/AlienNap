using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace AlienNap {
 // Diagnostic records are separate from the v2 settings file and can never create a proof.
 sealed class DisplayDetails {
  internal readonly XElement Data;
  internal readonly DateTimeOffset Captured;
  internal readonly bool FromTest;
  internal readonly string Fingerprint;
  internal IEnumerable<XElement> Screens {get{return Data.Elements("screen");}}
  static readonly string[] desktop={"width","height","x","y","rotation","scaling","route"};
  static readonly string[] mode={"sourceWidth","sourceHeight","sourceX","sourceY","signalWidth","signalHeight","refreshN","refreshD","syncN","syncD","colorState"};

  DisplayDetails(XElement data,DateTimeOffset captured,bool tested){
   Data=data;Captured=captured;FromTest=tested;Fingerprint=(string)data.Attribute("key");
  }
  static string Digest(string value){
   using(var sha=SHA256.Create())
    return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(value))).Replace("-","");
  }
  internal static DisplayDetails Capture(XElement snapshot,ProofProfile profile,DateTimeOffset when,bool tested){
   var configuration=ProofConfiguration.Read(snapshot);
   if(configuration==null||profile!=null&&(!profile.VerifiedAt.HasValue||!profile.Matches(configuration)||profile.MonitorCount!=configuration.MonitorCount))return null;
   var data=new XElement("layout",new XAttribute("key",configuration.Fingerprint),
    new XAttribute("origin",tested?"test":"match"),new XAttribute("captured",when.ToString("o",CultureInfo.InvariantCulture)));
   if(profile!=null)data.Add(new XAttribute("verified",profile.VerifiedAt.Value.ToString("o",CultureInfo.InvariantCulture)));
   foreach(var m in snapshot.Elements("monitor").OrderByDescending(m=>(bool)m.Attribute("target")).ThenBy(m=>(int)m.Attribute("x"))){
    var screen=new XElement("screen",new XAttribute("id",Digest((string)m.Attribute("identity"))),
     new XAttribute("target",(bool)m.Attribute("target")),new XAttribute("label",(string)m.Attribute("color")));
    foreach(string key in desktop)screen.Add(new XAttribute(m.Attribute(key)));
    foreach(string key in mode){
     var value=m.Element("mode").Attribute(key);
     if(value==null)return null;
     screen.Add(new XAttribute(value));
    }
    data.Add(screen);
   }
   return new DisplayDetails(data,when,tested);
  }
  internal XElement Write(){
   return new XElement("record",new XAttribute("checksum",Digest(Data.ToString(SaveOptions.DisableFormatting))),new XElement(Data));
  }
  internal static DisplayDetails Read(XElement record,ProofProfile profile){
   var data=record.Element("layout");
   if(data==null||profile.RequiresConfirmation||!profile.VerifiedAt.HasValue||
      (string)data.Attribute("key")!=profile.Fingerprint||
      (string)data.Attribute("verified")!=profile.VerifiedAt.Value.ToString("o",CultureInfo.InvariantCulture)||
      (string)record.Attribute("checksum")!=Digest(data.ToString(SaveOptions.DisableFormatting)))return null;
   DateTimeOffset when;
   string origin=(string)data.Attribute("origin");
   if((origin!="match"&&origin!="test")||!DateTimeOffset.TryParseExact((string)data.Attribute("captured"),"o",
      CultureInfo.InvariantCulture,DateTimeStyles.None,out when))return null;
   var rows=data.Elements("screen").ToArray();
   if(rows.Length!=profile.MonitorCount||rows.Select(m=>(string)m.Attribute("id")).Distinct().Count()!=rows.Length||
      rows.Count(m=>(string)m.Attribute("target")=="true")!=1||
      rows.Count(m=>(string)m.Attribute("target")=="true"&&(string)m.Attribute("id")==Digest(profile.Target))!=1)return null;
   foreach(var row in rows){
    if(!ProofConfiguration.IsFingerprint((string)row.Attribute("id"))||!ProofConfiguration.IsFingerprint((string)row.Attribute("route"))||
       row.Attribute("label")==null||row.Attribute("label").Value.Length>80)return null;
    if((string)row.Attribute("target")!="true"&&(string)row.Attribute("target")!="false")return null;
    foreach(var key in desktop.Concat(mode)){
     if(key=="route"||key=="colorState")continue;
     long number;
     if(!long.TryParse((string)row.Attribute(key),NumberStyles.Integer,CultureInfo.InvariantCulture,out number)||
        number<int.MinValue||number>uint.MaxValue)return null;
    }
    var check=new XElement("monitor",new XAttribute("color",row.Attribute("label").Value),desktop.Select(k=>row.Attribute(k)),new XElement("mode",mode.Select(k=>row.Attribute(k))));
    if(DisplayModes.Problem(check)!=null)return null;
   }
   return new DisplayDetails(data,when,origin=="test");
  }
 }

 sealed class DisplayArchive {
  readonly string path;
  readonly Dictionary<string,DisplayDetails> records=new Dictionary<string,DisplayDetails>();
  const int MaxChars=1048576;
  internal DisplayArchive(string path){this.path=path;}
  internal DisplayDetails Get(ProofProfile profile){
   DisplayDetails saved;
   return profile!=null&&!profile.RequiresConfirmation&&profile.VerifiedAt.HasValue&&records.TryGetValue(profile.Fingerprint,out saved)&&
    (string)saved.Data.Attribute("verified")==profile.VerifiedAt.Value.ToString("o",CultureInfo.InvariantCulture)?saved:null;
  }
  internal bool Load(ProofProfiles profiles){
   records.Clear();
   try{
    if(!File.Exists(path))return true;
    using(var reader=XmlReader.Create(path,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,IgnoreWhitespace=true,MaxCharactersInDocument=MaxChars})){
     var root=XElement.Load(reader);
     if(root.Name!="displayDetails"||(string)root.Attribute("version")!="1")return false;
     bool readable=true;
     foreach(var item in root.Elements("record").Take(ProofProfiles.Limit)){
      var layout=item.Element("layout");
      if(layout==null){readable=false;continue;}
      var profile=profiles.Entries.FirstOrDefault(p=>!p.RequiresConfirmation&&p.Fingerprint==(string)layout.Attribute("key"));
      if(profile==null)continue;
      var record=DisplayDetails.Read(item,profile);
      if(record==null){readable=false;continue;}
      records[profile.Fingerprint]=record;
     }
     return readable;
    }
   }catch(Exception){records.Clear();return false;}
  }
  internal bool Prune(ProofProfiles profiles){
   var keep=new HashSet<string>(profiles.Entries.Where(p=>Get(p)!=null).Select(p=>p.Fingerprint));
   var remove=records.Keys.Where(k=>!keep.Contains(k)).ToArray();
   foreach(string key in remove)records.Remove(key);
   if(remove.Length!=0)Save();
   return remove.Length!=0;
  }
  internal void Remember(ProofProfile profile,XElement snapshot,bool tested,DateTimeOffset when){
   if(profile==null||profile.RequiresConfirmation||!tested&&Get(profile)!=null)return;
   var entry=DisplayDetails.Capture(snapshot,profile,when,tested);
   if(entry==null)return;
   records[profile.Fingerprint]=entry;
   Save();
  }
  void Save(){
   if(path==null)return;
   try{
    var root=new XElement("displayDetails",new XAttribute("version",1),records.Values.Select(d=>d.Write()));
    if(root.ToString().Length>MaxChars-128)throw new IOException();
    Store.SaveSettings(path,root);
   }catch(Exception){Store.Log("display details: save failed");}
  }
 }
}
