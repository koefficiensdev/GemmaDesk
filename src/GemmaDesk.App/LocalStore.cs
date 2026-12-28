using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using GemmaDesk.Core;

namespace GemmaDesk.App;
public sealed class TaskSession {
    public string Id {get;set;}=Guid.NewGuid().ToString("N");
    public string Title {get;set;}="New task";
    public List<ChatLine> Lines {get;set;}=new();
}
internal static class LocalStore {
    private static readonly string Root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"GemmaDesk");
    private static readonly JsonSerializerOptions Opt=new(){WriteIndented=true};
    public static AgentSettings LoadSettings(){try{return (JsonSerializer.Deserialize<AgentSettings>(File.ReadAllText(Path.Combine(Root,"settings.json")))??Defaults()) with{ApiKey=""};}catch{return Defaults();}}
    public static AgentSettings Defaults()=>new("http://localhost:8000/v1","google/gemma-4-31B-it","",ApiMode.OpenAiTools,false);
    public static List<TaskSession> LoadSessions(){try{return JsonSerializer.Deserialize<List<TaskSession>>(File.ReadAllText(Path.Combine(Root,"threads.json")))??new();}catch{return new();}}
    public static void SaveSettings(AgentSettings s)=>Write("settings.json",s with {ApiKey=""});
    public static void SaveSessions(List<TaskSession> s)=>Write("threads.json",s);
    private static void Write<T>(string name,T obj){Directory.CreateDirectory(Root);var file=Path.Combine(Root,name);var temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";File.WriteAllText(temp,JsonSerializer.Serialize(obj,Opt));File.Move(temp,file,true);}
}
