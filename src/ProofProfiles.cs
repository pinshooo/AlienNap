using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;

namespace AlienNap {
 sealed class ProofConfiguration {
  public readonly string Fingerprint, PreviousFingerprint, Connections, Target;
  public readonly int MonitorCount;

  ProofConfiguration(string fingerprint,string previousFingerprint,string connections,string target,int count){
   Fingerprint=fingerprint;PreviousFingerprint=previousFingerprint;Connections=connections;Target=target;MonitorCount=count;
  }

  internal static bool IsFingerprint(string value){return value!=null&&value.Length==64&&value.All(Uri.IsHexDigit);}

  static bool HasEdid(string identity){
   int separator=identity==null?-1:identity.IndexOf('|');
   return separator>0&&identity.StartsWith("DISPLAY\\",StringComparison.OrdinalIgnoreCase)&&
    !identity.Substring(0,separator).Any(ch=>char.IsWhiteSpace(ch)||char.IsControl(ch)||ch==';'||ch==':')&&
    IsFingerprint(identity.Substring(separator+1));
  }

  internal static ProofConfiguration Read(XElement snapshot){
   if((string)snapshot.Attribute("pathsComplete")!="true")return null;
   var monitors=snapshot.Elements("monitor").ToArray();
   var targets=monitors.Where(m=>(string)m.Attribute("target")=="true").ToArray();
   if(targets.Length!=1)return null;
   string target=(string)targets[0].Attribute("identity");
   if(!Worker.ValidIdentity(target))return null;
   var ids=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
   var displays=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
   foreach(var monitor in monitors){
    string id=(string)monitor.Attribute("identity"), display=(string)monitor.Attribute("gdi"), color=(string)monitor.Attribute("color");
    int coordinate,width,height,rotation,scaling;
    if(!HasEdid(id)||DisplayModes.Problem(monitor)!=null||!ids.Add(id)||string.IsNullOrEmpty(display)||!displays.Add(display)||
      !int.TryParse((string)monitor.Attribute("x"),out coordinate)||!int.TryParse((string)monitor.Attribute("y"),out coordinate)||
      !int.TryParse((string)monitor.Attribute("width"),out width)||width<=0||
      !int.TryParse((string)monitor.Attribute("height"),out height)||height<=0||!KnownColor(color)||
      !IsFingerprint((string)monitor.Attribute("route"))||
      !int.TryParse((string)monitor.Attribute("rotation"),out rotation)||rotation<1||rotation>4||
      !int.TryParse((string)monitor.Attribute("scaling"),out scaling)||scaling<1||scaling>5)return null;
   }
   using(var sha=SHA256.Create()){
    string key=BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(Client.Topology(snapshot)))).Replace("-","");
    string previous=BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(Client.Topology(snapshot,false)))).Replace("-","");
    return new ProofConfiguration(key,previous,NapPolicy.ConnectionKey(snapshot),target,monitors.Length);
   }
  }

  static bool KnownColor(string color){
   if(color==null)return false;
   const string hdr="HDR / Advanced Color 有効";
   return color=="SDR"||color==hdr||color.StartsWith("SDR · ",StringComparison.Ordinal)||color.StartsWith(hdr+" · ",StringComparison.Ordinal);
  }

  internal bool Matches(string fingerprint,string target){
   return Fingerprint==fingerprint&&Target==target;
  }
 }

 sealed class ProofProfile {
  public readonly string Fingerprint, Target, LegacyConnections, Name;
  public readonly int MonitorCount;
  public readonly DateTimeOffset? VerifiedAt;
  public readonly bool RequiresConfirmation;

  public ProofProfile(string fingerprint,string target,string legacyConnections,int count,string name,DateTimeOffset? verifiedAt,bool recheck=false){
   Fingerprint=fingerprint;Target=target;LegacyConnections=legacyConnections;MonitorCount=count;Name=name;VerifiedAt=verifiedAt;
   RequiresConfirmation=recheck||legacyConnections!=null;
  }
  public bool IsLegacy {get{return LegacyConnections!=null;}}
  public bool Matches(ProofConfiguration configuration){
   return !RequiresConfirmation&&configuration!=null&&configuration.Matches(Fingerprint,Target);
  }
  public ProofProfile WithName(string name){
   return new ProofProfile(Fingerprint,Target,LegacyConnections,MonitorCount,name,VerifiedAt,RequiresConfirmation);
  }
 }

 sealed class ProofProfiles {
  const string ElementName="napProofProfiles", Version="2";
  public const int Limit=20, NameLimit=60;
  readonly List<ProofProfile> entries;
  public IReadOnlyList<ProofProfile> Entries {get{return entries.ToArray();}}
  public int Count {get{return entries.Count;}}

  public ProofProfiles(){entries=new List<ProofProfile>();}
  ProofProfiles(IEnumerable<ProofProfile> source){entries=new List<ProofProfile>(source);}
  public ProofProfiles Copy(){return new ProofProfiles(entries);}

  public ProofProfile Match(ProofConfiguration current){return entries.Find(item=>item.Matches(current));}
  public ProofProfile ForTest(ProofConfiguration current){
   return Match(current)??entries.Find(item=>item.RequiresConfirmation&&
    (item.IsLegacy?item.LegacyConnections==current.Connections:item.Target==current.Target&&item.Fingerprint==current.PreviousFingerprint));
  }
  public bool CanConfirm(ProofConfiguration current){return Count<Limit||ForTest(current)!=null;}
  public void Confirm(ProofConfiguration current,DateTimeOffset when,string name){
   var previous=ForTest(current);
   if(previous==null&&Count>=Limit)throw new InvalidOperationException();
   var profile=new ProofProfile(current.Fingerprint,current.Target,null,current.MonitorCount,previous==null?name:previous.Name,when);
   if(previous==null)entries.Add(profile);
   else entries[entries.IndexOf(previous)]=profile;
  }
  public bool Rename(ProofProfile item,string name){
   int index=entries.IndexOf(item);
   if(index<0)return false;
   entries[index]=item.WithName(NormalizeName(name));
   return true;
  }
  public bool Remove(ProofProfile item){return entries.Remove(item);}

  static string NormalizeName(string value){
   string name=new string((value??"").Where(ch=>!char.IsControl(ch)).ToArray()).Trim();
   return name.Length<=NameLimit?name:name.Substring(0,NameLimit).TrimEnd();
  }
  static ProofProfile Legacy(string connections,string name){
   string[] ids=connections.Split(';');
   if(!ids.Any(Worker.ValidIdentity))return null;
   return new ProofProfile(null,null,connections,ids.Length,name,null);
  }
  internal static ProofProfiles Load(XElement settings,out bool incompatible,out bool migrate){
   var profiles=new ProofProfiles();
   incompatible=migrate=false;
   var section=settings.Element(ElementName);
   if(section==null){
    string previous=(string)settings.Attribute("napProofV1");
    if(string.IsNullOrEmpty(previous))return profiles;
    var legacy=NapPolicy.CompatibleProof(settings)?Legacy(previous,""):null;
    incompatible=legacy==null;
    if(legacy!=null){profiles.entries.Add(legacy);migrate=true;}
    return profiles;
   }
   string version=(string)section.Attribute("version");
   if(version!=Version&&version!="1"){incompatible=true;return profiles;}
   migrate=version=="1";
   foreach(var row in section.Elements("profile").Take(Limit)){
    string name=NormalizeName((string)row.Attribute("name"));
    string legacyKey=(string)row.Attribute("legacy");
    if(!string.IsNullOrEmpty(legacyKey)){
     var legacy=Legacy(legacyKey,name);
     if(legacy!=null&&!profiles.entries.Any(p=>p.LegacyConnections==legacyKey))profiles.entries.Add(legacy);
     continue;
    }
    string key=(string)row.Attribute("topology"),target=(string)row.Attribute("target");
    int count;
    DateTimeOffset when;
    if(!ProofConfiguration.IsFingerprint(key)||!Worker.ValidIdentity(target)||
      !int.TryParse((string)row.Attribute("monitors"),out count)||count<=0||
      !DateTimeOffset.TryParseExact((string)row.Attribute("verifiedAt"),"o",System.Globalization.CultureInfo.InvariantCulture,
       System.Globalization.DateTimeStyles.None,out when)||profiles.entries.Any(p=>p.Fingerprint==key))continue;
    profiles.entries.Add(new ProofProfile(key,target,null,count,name,when,migrate||row.Attribute("recheck")!=null));
   }
   return profiles;
  }
  internal void Write(XElement settings){
   settings.SetAttributeValue("napProofV1",null);
   settings.SetAttributeValue("napProofPolicy",null);
   settings.Elements(ElementName).Remove();
   settings.Add(new XElement(ElementName,new XAttribute("version",Version),entries.Select(p=>p.IsLegacy
    ?new XElement("profile",new XAttribute("name",p.Name),new XAttribute("legacy",p.LegacyConnections))
    :new XElement("profile",new XAttribute("name",p.Name),new XAttribute("topology",p.Fingerprint),new XAttribute("target",p.Target),
     p.RequiresConfirmation?new XAttribute("recheck",true):null,
     new XAttribute("monitors",p.MonitorCount),new XAttribute("verifiedAt",p.VerifiedAt.Value.ToString("o",System.Globalization.CultureInfo.InvariantCulture))))));
  }
 }
}
