using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using GemmaDesk.Core;
using Forms=System.Windows.Forms;

namespace GemmaDesk.App;
internal sealed class DesktopTools {
    private readonly Window _window;private readonly Func<string> _destination;
    public DesktopTools(Window window,Func<string> destination){_window=window;_destination=destination;}
    public static IReadOnlyList<ToolSpec> Specs {get;}=new ToolSpec[]{
        new("desktop_windows","List visible top-level window titles and handles; may disclose work titles to your configured API.",J.Schema(),true),
        new("desktop_focus","Activate a window handle returned by desktop_windows.",J.Schema(("handle","string","Decimal window handle")),true),
        new("desktop_screenshot","Capture the primary screen as PNG and send it to the configured vision API. User approval required every time. Coordinates are physical screen pixels.",J.Schema(),true),
        new("desktop_move","Move mouse on primary screen to a physical pixel coordinate.",J.Schema(("x","integer","Horizontal pixel"),("y","integer","Vertical pixel"),("expected_handle","string","Target window handle from desktop_windows or screenshot")),true),
        new("desktop_click","Move and click a primary-screen physical coordinate.",J.Schema(("x","integer","Horizontal pixel"),("y","integer","Vertical pixel"),("button","string","left or right or double"),("expected_handle","string","Target window handle")),true),
        new("desktop_scroll","Scroll on current pointer location; positive up, negative down.",J.Schema(("notches","integer","-10 through 10"),("expected_handle","string","Target window handle")),true),
        new("desktop_type","Type Unicode text into the currently focused window. Does not read the clipboard.",J.Schema(("text","string","Up to 400 characters"),("expected_handle","string","Target window handle")),true),
        new("desktop_key","Send one supported shortcut or navigation key (Enter, Escape, Tab, Backspace, Delete, Up, Down, Left, Right, Ctrl+A, Ctrl+S, Ctrl+F, Ctrl+C, Ctrl+V, Ctrl+Z).",J.Schema(("key","string","Supported key or shortcut"),("expected_handle","string","Target window handle")),true)
    };
    public Task<ToolResult> ExecuteAsync(ToolCall c,CancellationToken cancel)=>_window.Dispatcher.InvokeAsync(()=>ExecuteOnUiAsync(c,cancel)).Task.Unwrap();
    private async Task<ToolResult> ExecuteOnUiAsync(ToolCall c,CancellationToken ct){
        ct.ThrowIfCancellationRequested();
        if(c.Name=="desktop_windows"){
            var lines=new List<string>();
            Native.EnumWindows((h,l)=>{if(Native.IsWindowVisible(h)&&h!=new System.Windows.Interop.WindowInteropHelper(_window).Handle){var sb=new StringBuilder(240);if(Native.GetWindowText(h,sb,sb.Capacity)>0&&lines.Count<100)lines.Add($"{h.ToInt64()} · {sb}");}return true;},IntPtr.Zero);
            return new(string.Join("\n",lines));
        }
        var state=_window.WindowState;
        // The confirmation UI must not obscure the target. Restore it after each action.
        _window.WindowState=WindowState.Minimized;
        try{
            await Task.Delay(350,ct);ct.ThrowIfCancellationRequested();
            var a=c.Arguments;
            IntPtr target=IntPtr.Zero;
            if(c.Name is "desktop_move" or "desktop_click" or "desktop_scroll" or "desktop_type" or "desktop_key"){
                if(!long.TryParse(a.Str("expected_handle",24),out var nTarget))throw new ArgumentException("Invalid target window handle.");
                target=new IntPtr(nTarget);
                if(!Native.IsWindow(target)||Native.GetForegroundWindow()!=target)throw new InvalidOperationException("The selected target no longer has focus. Inspect and activate it again.");
            }
            var bounds=Forms.Screen.PrimaryScreen?.Bounds??throw new InvalidOperationException("No interactive primary display.");
            switch(c.Name){
                case "desktop_focus":
                    if(!long.TryParse(a.Str("handle",24),out var n))throw new ArgumentException("Invalid window handle.");
                    var hwnd=new IntPtr(n);if(!Native.IsWindow(hwnd)||!Native.IsWindowVisible(hwnd))throw new InvalidOperationException("Window not visible.");
                    Native.ShowWindow(hwnd,9);if(!Native.SetForegroundWindow(hwnd))return new("Windows prevented foreground activation. Select the target window manually.");return new("Target window activated.");
                case "desktop_screenshot":
                    if(bounds.Width>10000||bounds.Height>10000)throw new InvalidOperationException("Display capture too large.");
                    using(var bmp=new Bitmap(bounds.Width,bounds.Height,PixelFormat.Format24bppRgb)){
                        using(var g=Graphics.FromImage(bmp))g.CopyFromScreen(bounds.X,bounds.Y,0,0,bounds.Size,CopyPixelOperation.SourceCopy);
                        using var mem=new MemoryStream();bmp.Save(mem,ImageFormat.Png);
                        if(mem.Length>12_000_000)throw new InvalidOperationException("Screenshot exceeds 12 MB.");
                        var foreground=Native.GetForegroundWindow().ToInt64();var bytes=mem.ToArray();
                        _window.WindowState=state==WindowState.Minimized?WindowState.Normal:state;
                        ct.ThrowIfCancellationRequested();
                        if(!ReviewScreenshot(bytes))return new("User declined screenshot transmission. No image was sent.");
                        return new($"Primary screen {bounds.Width} × {bounds.Height}; origin ({bounds.X},{bounds.Y}); physical pixel coordinates; foreground window handle {foreground}.","data:image/png;base64,"+Convert.ToBase64String(bytes));
                    }
                case "desktop_move":
                case "desktop_click":
                    int x=a.Int("x",bounds.Left,bounds.Right-1),y=a.Int("y",bounds.Top,bounds.Bottom-1);
                    if(Native.GetAncestor(Native.WindowFromPoint(new Native.POINT(x,y)),2)!=target)throw new InvalidOperationException("Coordinate is outside the expected target window.");
                    var button=c.Name=="desktop_click"?a.Str("button",12):"";
                    if(c.Name=="desktop_click"&&button is not ("left" or "right" or "double"))throw new ArgumentException("Invalid button.");
                    if(!Native.SetCursorPos(x,y))throw new InvalidOperationException("Windows denied cursor movement.");
                    if(c.Name=="desktop_click"){
                        uint down=button=="right"?0x0008u:0x0002u,up=button=="right"?0x0010u:0x0004u;
                        Native.Mouse(down);Native.Mouse(up);
                        if(button=="double"){await Task.Delay(90,ct);Native.Mouse(down);Native.Mouse(up);}
                    }
                    return new($"{c.Name} at ({x},{y}).");
                case "desktop_scroll":
                    if(!Native.GetCursorPos(out var cursor)||Native.GetAncestor(Native.WindowFromPoint(cursor),2)!=target)throw new InvalidOperationException("Pointer is outside the expected target.");
                    var steps=a.Int("notches",-10,10);Native.Mouse(0x0800,unchecked((uint)(steps*120)));return new("Scrolled "+steps+" notches.");
                case "desktop_type":
                    var text=a.Str("text",400);foreach(char ch in text){ct.ThrowIfCancellationRequested();Native.TypeChar(ch);}return new("Typed "+text.Length+" characters.");
                case "desktop_key":
                    var key=a.Str("key",16);Native.Shortcut(key);return new("Sent "+key+".");
                default:throw new InvalidOperationException("Unknown desktop tool.");
            }
        }finally{
            // The window returns after every action, so the human can inspect progress.
            _window.WindowState=state==WindowState.Minimized?WindowState.Normal:state;
        }
    }
    private bool ReviewScreenshot(byte[] png){
        var image=new System.Windows.Media.Imaging.BitmapImage();using(var stream=new MemoryStream(png)){image.BeginInit();image.CacheOption=System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;image.StreamSource=stream;image.EndInit();image.Freeze();}
        var dialog=new Window{Title="Review screenshot before sending",Owner=_window,Width=920,Height=690,WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=System.Windows.Media.Brushes.Black};
        var panel=new System.Windows.Controls.DockPanel{Margin=new Thickness(14)};var header=new System.Windows.Controls.TextBlock{Text="This exact screenshot will be sent to: "+_destination()+"\nDo not send confidential work, passwords, financial or personal information.",TextWrapping=TextWrapping.Wrap,Foreground=System.Windows.Media.Brushes.White,Margin=new Thickness(0,0,0,10)};System.Windows.Controls.DockPanel.SetDock(header,System.Windows.Controls.Dock.Top);panel.Children.Add(header);
        var buttons=new System.Windows.Controls.StackPanel{Orientation=System.Windows.Controls.Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};var deny=new System.Windows.Controls.Button{Content="Do not send",IsCancel=true};var send=new System.Windows.Controls.Button{Content="Send screenshot"};send.Click+=(_,_)=>dialog.DialogResult=true;buttons.Children.Add(deny);buttons.Children.Add(send);System.Windows.Controls.DockPanel.SetDock(buttons,System.Windows.Controls.Dock.Bottom);panel.Children.Add(buttons);panel.Children.Add(new System.Windows.Controls.Image{Source=image,Stretch=System.Windows.Media.Stretch.Uniform});dialog.Content=panel;return dialog.ShowDialog()==true;
    }
    private static class Native {
        [StructLayout(LayoutKind.Sequential)]internal struct POINT{public int X,Y;public POINT(int x,int y){X=x;Y=y;}}
        [DllImport("user32.dll")]internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]internal static extern IntPtr WindowFromPoint(POINT point);
        [DllImport("user32.dll")]internal static extern IntPtr GetAncestor(IntPtr h,uint flags);
        [DllImport("user32.dll")]internal static extern bool GetCursorPos(out POINT point);
        internal delegate bool EnumProc(IntPtr h,IntPtr l);
        [DllImport("user32.dll")]internal static extern bool EnumWindows(EnumProc cb,IntPtr l);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]internal static extern int GetWindowText(IntPtr h,StringBuilder t,int len);
        [DllImport("user32.dll")]internal static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")]internal static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")]internal static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")]internal static extern bool ShowWindow(IntPtr h,int code);
        [DllImport("user32.dll")]internal static extern bool SetCursorPos(int x,int y);
        [DllImport("user32.dll",EntryPoint="mouse_event")]private static extern void MouseEvent(uint flags,uint dx,uint dy,uint data,UIntPtr extra);
        internal static void Mouse(uint flags,uint data=0)=>MouseEvent(flags,0,0,data,UIntPtr.Zero);
        [StructLayout(LayoutKind.Sequential)]private struct INPUT {public uint type;public UNION u;}
        [StructLayout(LayoutKind.Explicit)]private struct UNION {[FieldOffset(0)]public KEYBDINPUT ki;[FieldOffset(0)]public MOUSEINPUT mi;}
        [StructLayout(LayoutKind.Sequential)]private struct KEYBDINPUT {public ushort wVk,wScan;public uint dwFlags,time;public UIntPtr extra;}
        [StructLayout(LayoutKind.Sequential)]private struct MOUSEINPUT {public int dx,dy;public uint data,flags,time;public UIntPtr extra;}
        [DllImport("user32.dll",SetLastError=true)]private static extern uint SendInput(uint count,INPUT[] inputs,int size);
        private static INPUT K(ushort vk,ushort scan,uint flags)=>new(){type=1,u=new(){ki=new(){wVk=vk,wScan=scan,dwFlags=flags}}};
        private static void Send(params INPUT[] input){if(SendInput((uint)input.Length,input,Marshal.SizeOf<INPUT>())!=input.Length)throw new InvalidOperationException("Windows blocked input (target may be elevated).");}
        internal static void TypeChar(char c)=>Send(K(0,c,4),K(0,c,6));
        internal static void Shortcut(string key){
            var n=key.ToUpperInvariant();bool ctrl=n.StartsWith("CTRL+");
            ushort vk=n switch {"ENTER"=>0x0D,"ESCAPE"=>0x1B,"TAB"=>0x09,"BACKSPACE"=>0x08,"DELETE"=>0x2E,"UP"=>0x26,"DOWN"=>0x28,"LEFT"=>0x25,"RIGHT"=>0x27,"CTRL+A"=>0x41,"CTRL+S"=>0x53,"CTRL+F"=>0x46,"CTRL+C"=>0x43,"CTRL+V"=>0x56,"CTRL+Z"=>0x5A,_=>throw new ArgumentException("Unsupported shortcut.")};
            if(ctrl)Send(K(0x11,0,0),K(vk,0,0),K(vk,0,2),K(0x11,0,2));else Send(K(vk,0,0),K(vk,0,2));
        }
    }
}
