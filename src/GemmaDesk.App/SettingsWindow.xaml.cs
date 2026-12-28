using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;
using System.Threading;
using System.Windows;
using GemmaDesk.Core;

namespace GemmaDesk.App;
public partial class SettingsWindow : Window {
    public AgentSettings Settings {get;private set;}
    public SettingsWindow(AgentSettings settings){Settings=settings;InitializeComponent();EndpointBox.Text=settings.Endpoint;ModelBox.Text=settings.Model;ModeBox.SelectedIndex=(int)settings.Mode;KeyBox.Password=settings.ApiKey;VisionBox.IsChecked=settings.Vision;StepBox.Text=settings.MaxSteps.ToString();}
    private AgentSettings Read(){
        if(!int.TryParse(StepBox.Text,out var step)||step<1||step>32)throw new ArgumentException("Max steps must be 1–32.");
        var s=new AgentSettings(EndpointBox.Text.Trim(),ModelBox.Text.Trim(),KeyBox.Password,(ApiMode)Math.Max(0,ModeBox.SelectedIndex),VisionBox.IsChecked==true,step);
        using var api=new AgentApi(s);return s;
    }
    private void Mode_Changed(object sender,System.Windows.Controls.SelectionChangedEventArgs e){if(EndpointHelp!=null)EndpointHelp.Text=ModeBox.SelectedIndex==2?"Gemini base URL ending in /v1beta, or exact :generateContent URL.":"Base URL ending in /v1, or exact /chat/completions URL.";}
    private void Save_Click(object sender,RoutedEventArgs e){try{Settings=Read();DialogResult=true;}catch(Exception ex){TestStatus.Text=ex.Message;}}
    private async void Test_Click(object sender,RoutedEventArgs e){
        TestButton.IsEnabled=false;TestStatus.Text="Sending a small connection test…";
        try{var s=Read();using var api=new AgentApi(s with{MaxTokens=128});using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(30));var messages=new List<JsonObject>{new(){["role"]="system",["content"]="Respond with OK."},new(){["role"]="user",["content"]="Connection test. Reply OK."}};var reply=await api.CompleteAsync(messages,Array.Empty<ToolSpec>(),timeout.Token);TestStatus.Text="Connection responded: "+J.Clip(reply.Text,120);}
        catch(Exception ex){TestStatus.Text="Connection test failed: "+ex.Message;}finally{TestButton.IsEnabled=true;}
    }
}
