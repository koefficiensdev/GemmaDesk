using System.Text.Json;
using System.Text.Json.Nodes;

namespace GemmaDesk.Core;
public enum ApiMode { OpenAiTools, OpenAiJson, GeminiJson }
public sealed record AgentSettings(string Endpoint, string Model, string ApiKey, ApiMode Mode, bool Vision, int MaxSteps = 16, int MaxTokens = 4096);
public sealed record ToolCall(string Id, string Name, JsonObject Arguments);
public sealed record ToolResult(string Text, string? ImageDataUrl = null);
public sealed record ToolSpec(string Name, string Description, JsonObject Parameters, bool Approval);
public sealed record AgentEvent(string Kind, string Text, string? ImageDataUrl = null);
public sealed record ChatLine(string Role,string Text,DateTimeOffset At);
public interface IToolHost {
    IReadOnlyList<ToolSpec> Specs {get;}
    Task<ToolResult> ExecuteAsync(ToolCall call,CancellationToken cancel);
}
public interface IAgentApi {
    Task<ModelReply> CompleteAsync(IReadOnlyList<JsonObject> messages, IReadOnlyList<ToolSpec> specs, CancellationToken cancel);
}
public sealed record ModelReply(string Text, IReadOnlyList<ToolCall> Calls, JsonObject? NativeMessage = null);
public static class J {
    public static JsonObject Obj(object value) => (JsonObject)JsonSerializer.SerializeToNode(value)!;
    public static string Str(this JsonObject o,string key,int max=200_000) {
        if(o[key] is not JsonValue v || !v.TryGetValue<string>(out var s) || s is null) throw new ArgumentException($"Missing or invalid {key}.");
        if(s.Length>max)throw new ArgumentException($"{key} is too long.");
        return s;
    }
    public static int Int(this JsonObject o,string key,int min,int max) {
        if(o[key] is not JsonValue v || !v.TryGetValue<int>(out var i) || i<min || i>max)throw new ArgumentException($"Invalid {key} ({min}–{max}).");return i;
    }
    public static string Clip(string s,int max=36_000)=>s.Length<=max?s:s[..max]+"\n[truncated]";
    public static JsonObject Schema(params (string Name,string Type,string Description)[] fields) {
        var props=new JsonObject();var required=new JsonArray();
        foreach(var f in fields){props[f.Name]=new JsonObject{["type"]=f.Type,["description"]=f.Description};required.Add(f.Name);}
        return new JsonObject{["type"]="object",["properties"]=props,["required"]=required,["additionalProperties"]=false};
    }
}
