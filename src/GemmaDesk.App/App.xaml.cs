using System;
using System.IO;
using System.Windows;
namespace GemmaDesk.App;
public partial class App : System.Windows.Application {
    protected override void OnStartup(StartupEventArgs e){
        base.OnStartup(e);
        try{MainWindow=new MainWindow();MainWindow.Show();}
        catch(Exception ex){
            try{var dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"GemmaDesk");Directory.CreateDirectory(dir);File.WriteAllText(Path.Combine(dir,"startup-error.txt"),ex.ToString());}catch{}
            MessageBox.Show("GemmaDesk could not start: "+ex.Message,"GemmaDesk",MessageBoxButton.OK,MessageBoxImage.Error);Shutdown(1);
        }
    }
}
