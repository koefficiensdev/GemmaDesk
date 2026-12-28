using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GemmaDesk.Core;
using Forms=System.Windows.Forms;

namespace GemmaDesk.App;
public partial class MainWindow : Window {
    private List<TaskSession> _sessions;
    private TaskSession? _active;
    private AgentSettings _settings;
    private Workspace? _workspace;
    private LocalTools? _local;
    private CancellationTokenSource? _running;
    private TaskCompletionSource<bool>? _approval;
    private bool _ready;
    public MainWindow(){
        _settings=LocalStore.LoadSettings();_sessions=LocalStore.LoadSessions();
        InitializeComponent();
        if(_sessions.Count==0)_sessions.Add(new());
        Threads.ItemsSource=_sessions;_ready=true;Threads.SelectedIndex=0;
        UpdateHeader();
        PromptBox.Focus();
        Closed+=(_,_)=>{_running?.Cancel();_approval?.TrySetResult(false);_local?.Dispose();};
    }
    private Brush BrushFor(string key)=>(Brush)FindResource(key);
    private void UpdateHeader()=>HeaderModel.Text=_settings.Model+" · "+(_settings.Mode==ApiMode.OpenAiTools?"Native tools":"JSON mode");
    private void SaveSafely(){try{LocalStore.SaveSessions(_sessions);}catch(Exception e){StatusLabel.Text="Local history save failed: "+e.Message;}}
    private void Choose_Click(object sender,RoutedEventArgs e){
        if(_running!=null)return;
        using var dialog=new Forms.FolderBrowserDialog{Description="Choose a dedicated project folder whose contents may be provided to your configured model API.",UseDescriptionForTitle=true,ShowNewFolderButton=true};
        if(dialog.ShowDialog()!=Forms.DialogResult.OK)return;
        try{
            var workspace=new Workspace(dialog.SelectedPath);
            var consent=MessageBox.Show(this,"Choose this folder only if you are authorized to send its relevant contents to your configured model endpoint.\n\n"+workspace.Root+"\n\nFile reads/list/search may proceed without individual confirmation. Changes, commands, desktop actions, and screenshots require confirmation. This is not a full OS sandbox.","Authorize workspace",MessageBoxButton.OKCancel,MessageBoxImage.Warning);
            if(consent!=MessageBoxResult.OK)return;
            _local?.Dispose();_workspace=workspace;var desktop=new DesktopTools(this,()=>_settings.Endpoint);_local=new LocalTools(workspace,DesktopTools.Specs,desktop.ExecuteAsync);WorkspaceLabel.Text=workspace.Root;StatusLabel.Text="● Workspace ready";
        }catch(Exception ex){MessageBox.Show(this,ex.Message,"Workspace",MessageBoxButton.OK,MessageBoxImage.Warning);}
    }
    private void Settings_Click(object sender,RoutedEventArgs e){if(_running!=null)return;var window=new SettingsWindow(_settings){Owner=this};if(window.ShowDialog()==true){_settings=window.Settings;try{LocalStore.SaveSettings(_settings);}catch(Exception ex){StatusLabel.Text="Settings not saved: "+ex.Message;}UpdateHeader();}}
    private void New_Click(object sender,RoutedEventArgs e){if(_running!=null)return;var row=new TaskSession();_sessions.Insert(0,row);Threads.Items.Refresh();Threads.SelectedItem=row;LogPanel.Children.Clear();SaveSafely();PromptBox.Focus();}
    private void Threads_SelectionChanged(object sender,SelectionChangedEventArgs e){
        if(!_ready||_running!=null||Threads.SelectedItem is not TaskSession session)return;
        _active=session;ThreadTitle.Text=session.Title;ChatPanel.Children.Clear();LogPanel.Children.Clear();
        if(session.Lines.Count==0)Welcome();else foreach(var line in session.Lines)AddBubble(line.Role,line.Text,line.At);
        ChatScroll.ScrollToEnd();
    }
    private void Welcome(){
        var section=new StackPanel{Margin=new Thickness(10,45,10,20)};
        section.Children.Add(new TextBlock{Text="What should we build?",FontSize=30,FontWeight=FontWeights.SemiBold});
        section.Children.Add(new TextBlock{Text="GemmaDesk turns your instructions into real actions, using the Gemma 4 API you configure. Choose a safe project folder, and approve each change before it happens.",TextWrapping=TextWrapping.Wrap,Foreground=BrushFor("Muted"),FontSize=15,Margin=new Thickness(0,8,0,18)});
        foreach(var sample in new[]{"Inspect this project and explain the architecture.","Create a small .NET 8 console application and run its tests.","Find a bug in this code and propose an exact edit.","Inspect my current desktop and describe the visible application."}){
            var b=new Button{Content=new TextBlock{Text=sample,TextWrapping=TextWrapping.Wrap},HorizontalAlignment=HorizontalAlignment.Stretch,HorizontalContentAlignment=HorizontalAlignment.Left,Padding=new Thickness(12,10,12,10),Margin=new Thickness(0,4,0,4)};b.Click+=(_,_)=>{PromptBox.Text=sample;PromptBox.Focus();};section.Children.Add(b);
        }ChatPanel.Children.Add(section);
    }
    private void AddBubble(string role,string text,DateTimeOffset at){
        var box=new Border{Background=BrushFor(role=="user"?"Card":"Panel"),CornerRadius=new CornerRadius(10),BorderBrush=BrushFor("Line"),BorderThickness=new Thickness(1),Margin=new Thickness(0,0,0,12),Padding=new Thickness(14)};
        var p=new StackPanel();
        var header=new DockPanel();
        var who=new TextBlock{Text=role=="user"?"YOU":"GEMMA • AGENT",FontSize=11,FontWeight=FontWeights.Bold,Foreground=BrushFor(role=="user"?"Muted":"Accent")};
        var stamp=new TextBlock{Text=at.ToLocalTime().ToString("HH:mm"),HorizontalAlignment=HorizontalAlignment.Right,FontSize=11,Foreground=BrushFor("Muted")};
        DockPanel.SetDock(stamp,Dock.Right);header.Children.Add(stamp);header.Children.Add(who);p.Children.Add(header);
        var body=new TextBox{Text=text,IsReadOnly=true,TextWrapping=TextWrapping.Wrap,AcceptsReturn=true,Background=Brushes.Transparent,BorderThickness=new Thickness(0),Padding=new Thickness(0),Margin=new Thickness(0,8,0,0),FontSize=14,VerticalScrollBarVisibility=ScrollBarVisibility.Disabled};
        p.Children.Add(body);box.Child=p;ChatPanel.Children.Add(box);ChatScroll.ScrollToEnd();
    }
    private void Report(AgentEvent ev){
        if(!Dispatcher.CheckAccess()){Dispatcher.Invoke(()=>Report(ev));return;}
        if(ev.Kind=="status"){StatusLabel.Text="● "+ev.Text;return;}
        var p=new StackPanel();p.Children.Add(new TextBlock{Text=ev.Kind.ToUpperInvariant(),FontSize=10,FontWeight=FontWeights.SemiBold,Foreground=BrushFor(ev.Kind=="denied"?"Muted":"Accent")});
        p.Children.Add(new TextBox{Text=ev.Text,IsReadOnly=true,Background=Brushes.Transparent,BorderThickness=new Thickness(0),Padding=new Thickness(0),FontSize=11,TextWrapping=TextWrapping.Wrap,AcceptsReturn=true,MaxHeight=190,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(0,4,0,0)});
        LogPanel.Children.Add(new Border{Background=BrushFor("Card"),CornerRadius=new CornerRadius(7),Padding=new Thickness(9),Margin=new Thickness(0,0,0,8),Child=p});
        if(LogPanel.Children.Count>120)LogPanel.Children.RemoveAt(0);LogScroll.ScrollToEnd();
    }
    private Task<bool> ApproveAsync(ToolCall call,ToolSpec spec,CancellationToken cancel)=>Dispatcher.InvokeAsync(()=>ApproveOnUi(call,spec,cancel)).Task.Unwrap();
    private async Task<bool> ApproveOnUi(ToolCall call,ToolSpec spec,CancellationToken cancel){
        if(cancel.IsCancellationRequested)return false;
        var tcs=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);_approval=tcs;
        ApprovalTitle.Text="Approve "+call.Name+"?";ApprovalDetails.Text=call.Name switch {"run_powershell"=>"PowerShell (current Windows user):\n"+call.Arguments.Str("script")+"\n\nTimeout: "+call.Arguments.Int("timeout_seconds",1,120)+"s", "write_file"=>"File: "+call.Arguments.Str("path")+"\n\nNew content:\n"+call.Arguments.Str("content"), "replace_text"=>"File: "+call.Arguments.Str("path")+"\n\nOLD:\n"+call.Arguments.Str("old_text")+"\n\nNEW:\n"+call.Arguments.Str("new_text"), _=>call.Arguments.ToJsonString(new JsonSerializerOptions{WriteIndented=true})};
        ApprovalPanel.Visibility=Visibility.Visible;StatusLabel.Text="● Waiting for your approval";
        using var reg=cancel.Register(()=>tcs.TrySetCanceled(cancel));
        try{return await tcs.Task;}finally{_approval=null;ApprovalPanel.Visibility=Visibility.Collapsed;}
    }
    private void Approve_Click(object sender,RoutedEventArgs e)=>_approval?.TrySetResult(true);
    private void Deny_Click(object sender,RoutedEventArgs e)=>_approval?.TrySetResult(false);
    private void Stop_Click(object sender,RoutedEventArgs e)=>_running?.Cancel();
    private async void Send_Click(object sender,RoutedEventArgs e)=>await SendAsync();
    private async void Prompt_KeyDown(object sender,KeyEventArgs e){if(e.Key==Key.Enter&&(Keyboard.Modifiers&ModifierKeys.Control)!=0){e.Handled=true;await SendAsync();}}
    private async Task SendAsync(){
        if(_running!=null||_active==null)return;var prompt=PromptBox.Text.Trim();if(prompt.Length==0)return;
        if(_local==null){StatusLabel.Text="Choose and authorize a dedicated workspace first.";return;}
        if(prompt.Length>30_000){StatusLabel.Text="Prompt length exceeds 30,000 characters.";return;}
        AgentApi api;
        try{api=new AgentApi(_settings);}catch(Exception e){StatusLabel.Text=e.Message;return;}
        using(api){
            var session=_active;var history=session.Lines.ToArray();
            if(session.Lines.Count==0){ChatPanel.Children.Clear();session.Title=prompt.Replace("\n"," ").Replace("\r"," ");if(session.Title.Length>48)session.Title=session.Title[..48]+"…";ThreadTitle.Text=session.Title;Threads.Items.Refresh();}
            var user=new ChatLine("user",prompt,DateTimeOffset.Now);session.Lines.Add(user);AddBubble(user.Role,user.Text,user.At);SaveSafely();PromptBox.Clear();
            _running=new CancellationTokenSource();var ct=_running.Token;SendButton.IsEnabled=false;StopButton.IsEnabled=true;NewButton.IsEnabled=false;Threads.IsEnabled=false;PickWorkspace.IsEnabled=false;
            try{
                var runner=new AgentRunner(api,_local,_settings,ApproveAsync,Report);
                var answer=await Task.Run(()=>runner.RunAsync(history,prompt,ct),ct);
                var line=new ChatLine("assistant",answer,DateTimeOffset.Now);session.Lines.Add(line);AddBubble(line.Role,line.Text,line.At);StatusLabel.Text=answer.StartsWith("Action denied",StringComparison.Ordinal)?"● Action denied":"● Completed";
            }catch(OperationCanceledException){Report(new("denied","Task stopped by user."));StatusLabel.Text="● Stopped";}
            catch(Exception e){var line=new ChatLine("assistant","The request could not complete: "+e.Message,DateTimeOffset.Now);session.Lines.Add(line);AddBubble(line.Role,line.Text,line.At);StatusLabel.Text="● Error — check configuration";}
            finally{_running.Dispose();_running=null;SendButton.IsEnabled=true;StopButton.IsEnabled=false;NewButton.IsEnabled=true;Threads.IsEnabled=true;PickWorkspace.IsEnabled=true;ApprovalPanel.Visibility=Visibility.Collapsed;SaveSafely();PromptBox.Focus();}
        }
    }
    private void Explorer_Click(object sender,RoutedEventArgs e){if(_workspace!=null)Process.Start(new ProcessStartInfo(_workspace.Root){UseShellExecute=true});}
    private void Export_Click(object sender,RoutedEventArgs e){
        if(_active==null)return;var dialog=new Microsoft.Win32.SaveFileDialog{FileName="gemmadesk-conversation.md",Filter="Markdown|*.md",DefaultExt=".md"};
        if(dialog.ShowDialog(this)!=true)return;
        try{var sb=new StringBuilder("# "+_active.Title+"\n");foreach(var line in _active.Lines)sb.Append("\n## ").Append(line.Role).Append(" · ").Append(line.At.ToLocalTime().ToString("g")).Append("\n\n").Append(line.Text).Append('\n');File.WriteAllText(dialog.FileName,sb.ToString());StatusLabel.Text="● Conversation exported";}catch(Exception ex){StatusLabel.Text=ex.Message;}
    }
}
