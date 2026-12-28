using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using GemmaDesk.Core;

int passed=0;
void Check(bool ok,string name){if(!ok)throw new Exception("FAIL: "+name);Console.WriteLine("PASS "+name);passed++;}
void Throws(Action f,string name){try{f();}catch(Exception){Check(true,name);return;}throw new Exception("FAIL: "+name);}
var temp=Path.Combine(Path.GetTempPath(),"GemmaDesk-Test-"+Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(temp);
try{
    var ws=new Workspace(temp);
    ws.MakeDir("src");Check(Directory.Exists(Path.Combine(temp,"src")),"create directory");
    ws.Write("src/hello.cs","class Test { }");Check(ws.Read("src/hello.cs")=="class Test { }","write/read file");
    ws.Replace("src/hello.cs","Test","NewTest");Check(ws.Read("src/hello.cs")=="class NewTest { }","exact text replacement");
    Check(ws.Search("NewTest").Contains("hello.cs"),"search");
    Throws(()=>ws.Replace("src/hello.cs","missing","new"),"reject missing replacement");
    Throws(()=>ws.Resolve("../outside"),"reject path traversal");
    Throws(()=>ws.Resolve(Path.GetFullPath(temp)),"reject absolute path");
    Throws(()=>ws.Resolve(".env"),"reject env file");
    Throws(()=>ws.Resolve(".git/config"),"reject git private metadata");
    Throws(()=>ws.Resolve("src/hello.cs:stream"),"reject alternate data stream");
    Throws(()=>ws.Resolve("src/CON.txt"),"reject reserved device path");
    Throws(()=>ws.Resolve("src/.env.local"),"reject nested secret file");
    Throws(()=>ws.Resolve("src/hello.cs."),"reject trailing dot");
    ws.Write("a.txt","one");ws.Write("a.txt","two");Check(Directory.GetFiles(Path.Combine(temp,".gemmadesk-backups")).Length>=2,"backup versions");
    ws.Move("a.txt","b.txt");Check(!File.Exists(Path.Combine(temp,"a.txt"))&&ws.Read("b.txt")=="two","move");
    ws.Remove("b.txt");Check(!File.Exists(Path.Combine(temp,"b.txt")),"recoverable removal");
    Check(!ws.List(".").Contains(".gemmadesk-backups"),"hide backups from listing");
    Check(AgentApi.ParseText("{\"tool\":\"write_file\",\"arguments\":{\"path\":\"a\",\"content\":\"b\"}}").Calls.Count==1,"JSON protocol parses exact envelope");
    Check(AgentApi.ParseText("Here is a tool: {\"tool\":\"write_file\",\"arguments\":{}}").Calls.Count==0,"prose cannot execute");
    Check(AgentApi.ParseText("```json\n{\"tool\":\"write_file\",\"arguments\":{}}\n```").Calls.Count==0,"code fences cannot execute");
    var settings=new AgentSettings("http://127.0.0.1:8000/v1","test","fake-key",ApiMode.OpenAiTools,false);
    Throws(()=>new AgentApi(settings with {Endpoint="http://example.com/v1"}),"reject plaintext remote API");
    Throws(()=>new AgentApi(settings with {Endpoint="https://user:pass@example.com/v1"}),"reject URL credentials");
    using var tools=new LocalTools(ws);
    var spec=tools.Specs.Single(s=>s.Name=="write_file");
    Check(!AgentRunner.ValidArguments(new JsonObject{["path"]="test.txt"},spec.Parameters),"missing required argument");
    Check(!AgentRunner.ValidArguments(new JsonObject{["path"]="test.txt",["content"]="ok",["extra"]=true},spec.Parameters),"reject unexpected argument");
    Check(!AgentRunner.ValidArguments(new JsonObject{["path"]=123,["content"]="ok"},spec.Parameters),"reject wrong type");
    var call1="""{"choices":[{"message":{"role":"assistant","content":null,"tool_calls":[{"id":"call1","type":"function","function":{"name":"write_file","arguments":"{\"path\":\"approved.txt\",\"content\":\"approved\"}"}}]}}]}""";
    var final="""{"choices":[{"message":{"role":"assistant","content":"Done."}}]}""";
    using(var handler=new MockHandler(call1,final))
    using(var api=new AgentApi(settings,handler)){
        int approvals=0;var runner=new AgentRunner(api,tools,settings,(_,_,_)=>{approvals++;return Task.FromResult(true);},_=>{});
        var result=await runner.RunAsync(Array.Empty<ChatLine>(),"make file",CancellationToken.None);
        Check(result=="Done."&&approvals==1&&ws.Read("approved.txt")=="approved","native tool loop + execution approval");
        Check(handler.Bodies.Count==2&&handler.Bodies[0].Contains("\"tools\"")&&handler.Bodies[1].Contains("\"tool_call_id\":\"call1\""),"native API tool result protocol");
        Check(handler.Bodies.All(x=>!x.Contains("fake-key"))&&handler.Auth=="Bearer fake-key","API key in header only");
        Check(handler.Url=="http://127.0.0.1:8000/v1/chat/completions","endpoint construction");
    }
    using(var handler=new MockHandler(call1))
    using(var api=new AgentApi(settings,handler)){
        var runner=new AgentRunner(api,tools,settings,(_,_,_)=>Task.FromResult(false),_=>{});
        var before=File.GetLastWriteTimeUtc(Path.Combine(temp,"approved.txt"));
        var result=await runner.RunAsync(Array.Empty<ChatLine>(),"deny",CancellationToken.None);
        Check(result.Contains("denied")&&handler.Bodies.Count==1&&File.GetLastWriteTimeUtc(Path.Combine(temp,"approved.txt"))==before,"denied tool never executes");
    }
    var jsonSettings=settings with{Mode=ApiMode.OpenAiJson};
    var fallback=J.Obj(new{choices=new[]{new{message=new{content="{\"tool\":\"write_file\",\"arguments\":{\"path\":\"fallback.txt\",\"content\":\"fallback\"}}"}}}}).ToJsonString();
    using(var handler=new MockHandler(fallback,final))
    using(var api=new AgentApi(jsonSettings,handler)){
        var runner=new AgentRunner(api,tools,jsonSettings,(_,_,_)=>Task.FromResult(true),_=>{});
        Check(await runner.RunAsync(Array.Empty<ChatLine>(),"fallback",CancellationToken.None)=="Done."&&ws.Read("fallback.txt")=="fallback","JSON fallback tool loop");
        Check(!handler.Bodies[0].Contains("\"tool_choice\"")&&handler.Bodies[1].Contains("UNTRUSTED TOOL OUTPUT"),"JSON fallback carries tool results as data");
    }
    var gs=settings with{Mode=ApiMode.GeminiJson,Endpoint="https://example.test/v1beta",Model="gemma-4-31b-it"};
    using(var handler=new MockHandler("""{"candidates":[{"content":{"parts":[{"text":"OK"}]}}]}"""))
    using(var api=new AgentApi(gs,handler)){
        var r=await api.CompleteAsync(new[]{new JsonObject{["role"]="system",["content"]="test"},new JsonObject{["role"]="user",["content"]="hello"}},tools.Specs,CancellationToken.None);
        Check(r.Text=="OK"&&handler.Url=="https://example.test/v1beta/models/gemma-4-31b-it:generateContent"&&handler.GeminiKey=="fake-key","Gemini JSON protocol adapter");
        Check(handler.Bodies[0].Contains("systemInstruction")&&!handler.Bodies[0].Contains("fake-key"),"Gemini key header only");
    }
    var visionSettings=settings with{Vision=true};
    var screenshotHost=new MockVisionHost();
    var shot="""{"choices":[{"message":{"role":"assistant","content":null,"tool_calls":[{"id":"shot1","type":"function","function":{"name":"desktop_screenshot","arguments":"{}"}}]}}]}""";
    using(var handler=new MockHandler(shot,final))
    using(var api=new AgentApi(visionSettings,handler)){
        var r=new AgentRunner(api,screenshotHost,visionSettings,(_,_,_)=>Task.FromResult(true),_=>{});
        await r.RunAsync(Array.Empty<ChatLine>(),"test",CancellationToken.None);
        Check(handler.Bodies[1].Contains("data:image/png;base64,")&&handler.Bodies[1].Contains("image_url"),"approved vision content is encoded for the API");
    }
    using(var ps=new ProcessTools(ws)){
        if(OperatingSystem.IsWindows()){
            var res=await ps.RunAsync("Write-Output 'gemmadesk-ci'; exit 0",15,CancellationToken.None);
            Check(res.Contains("Exit code: 0")&&res.Contains("gemmadesk-ci"),"PowerShell output and exit status");
            var launched=ps.Launch(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"System32","WindowsPowerShell","v1.0","powershell.exe"),"-NoProfile -NonInteractive -Command \"Start-Sleep -Seconds 30\"");
            var pid=int.Parse(launched.Split("PID ")[1].Split('.')[0]);Check(ps.List().Contains(pid.ToString()),"owned process launch/list");
            Check(ps.Stop(pid).Contains("Stopped"),"stop owned process");
            Throws(()=>ps.Stop(Environment.ProcessId),"refuse non-owned process");
        }
    }
    Console.WriteLine($"PASS {passed} checks");
}finally{
    // Test directory is unique, created above, and all test files are synthetic.
    if(Path.GetFileName(temp).StartsWith("GemmaDesk-Test-",StringComparison.Ordinal)&&Directory.Exists(temp))Directory.Delete(temp,true);
}

sealed class MockHandler(params string[] replies):HttpMessageHandler {
    private readonly Queue<string> _replies=new(replies);
    public List<string> Bodies {get;}=new();
    public string? Auth {get;private set;}
    public string? GeminiKey {get;private set;}
    public string? Url {get;private set;}
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancellationToken){Bodies.Add(await request.Content!.ReadAsStringAsync(cancellationToken));Auth=request.Headers.Authorization?.ToString();GeminiKey=request.Headers.TryGetValues("x-goog-api-key",out var values)?values.Single():null;Url=request.RequestUri!.AbsoluteUri;return new(HttpStatusCode.OK){Content=new StringContent(_replies.Dequeue(),Encoding.UTF8,"application/json")};}
}
sealed class MockVisionHost:IToolHost{
    public IReadOnlyList<ToolSpec> Specs {get;}=new[]{new ToolSpec("desktop_screenshot","synthetic",J.Schema(),true)};
    public Task<ToolResult> ExecuteAsync(ToolCall c,CancellationToken ct)=>Task.FromResult(new ToolResult("synthetic image","data:image/png;base64,AAAA"));
}
