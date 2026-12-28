using System.Text;
namespace GemmaDesk.Core;

public sealed class Workspace {
    public string Root {get;}
    private readonly string _backupRoot;
    private static readonly UTF8Encoding Utf8=new(false,true);
    public Workspace(string root) {
        Root=Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        if(!Directory.Exists(Root))throw new DirectoryNotFoundException(Root);
        if((File.GetAttributes(Root)&FileAttributes.ReparsePoint)!=0)throw new InvalidOperationException("Choose a real folder, not a junction or symlink.");
        // Do not accept root folders or a complete user profile as the working scope.
        if(string.Equals(Root,Path.GetPathRoot(Root),StringComparison.OrdinalIgnoreCase)||string.Equals(Root,Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Select a dedicated project folder, not a drive or whole user profile.");
        // Reject reparse points along the path from the physical drive root.
        for(var dir=new DirectoryInfo(Root);dir!=null;dir=dir.Parent)
            if((dir.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidOperationException("Workspace ancestors cannot be junctions or symlinks.");
        _backupRoot=Path.Combine(Root,".gemmadesk-backups");
    }
    public static bool IsSecret(string part) {
        var n=part.ToLowerInvariant();
        return n is ".git" or ".ssh" or ".aws" or ".azure" or ".gemmadesk-backups" or "credentials" or "secrets" or "id_rsa" or "id_ed25519" or "secrets.json" or "appsettings.secrets.json" ||
            n.StartsWith(".env") || n.EndsWith(".pfx") || n.EndsWith(".pem") || n.EndsWith(".key") || n.Contains("credential") || n.Contains("private_key");
    }
    private static bool IsDevice(string name){var b=name.Split('.')[0].ToUpperInvariant();return b is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$" || (b.Length==4&&(b.StartsWith("COM")||b.StartsWith("LPT"))&&b[3] is >= '1' and <= '9');}
    public string Resolve(string relative,bool allowRoot=false) {
        if(string.IsNullOrWhiteSpace(relative))throw new ArgumentException("Path required.");
        if(Path.IsPathRooted(relative)||relative.Contains(':')||relative.Contains('\0'))throw new ArgumentException("Use a relative workspace path.");
        var parts=relative.Replace('\\','/').Split('/',StringSplitOptions.RemoveEmptyEntries);
        if(parts.Any(p=>p==".."||IsSecret(p)||IsDevice(p)||p.EndsWith('.')&&p!="."||p.EndsWith(' ')))throw new UnauthorizedAccessException("Unsafe or protected path.");
        var full=Path.GetFullPath(Path.Combine(Root,relative));var prefix=Root+Path.DirectorySeparatorChar;
        if(!full.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)&&!(allowRoot&&string.Equals(full,Root,StringComparison.OrdinalIgnoreCase)))throw new UnauthorizedAccessException("Path outside workspace.");
        var check=Root;
        foreach(var p in Path.GetRelativePath(Root,full).Split(Path.DirectorySeparatorChar,StringSplitOptions.RemoveEmptyEntries)) {
            if(p==".")continue; check=Path.Combine(check,p);
            try {if((File.GetAttributes(check)&FileAttributes.ReparsePoint)!=0)throw new UnauthorizedAccessException("Junction/symlink denied.");}
            catch(FileNotFoundException){} catch(DirectoryNotFoundException){}
        }
        return full;
    }
    public string Read(string relative) {
        var path=Resolve(relative); var info=new FileInfo(path);
        if(!info.Exists)throw new FileNotFoundException(relative);
        if(info.Length>250_000)throw new InvalidOperationException("File exceeds the 250 KB text-read limit.");
        var text=File.ReadAllText(path,Utf8);if(text.Contains('\0'))throw new InvalidOperationException("Binary file denied.");
        return text;
    }
    public string List(string relative) {
        var dir=Resolve(relative,true); if(!Directory.Exists(dir))throw new DirectoryNotFoundException(relative);
        return string.Join("\n",new DirectoryInfo(dir).EnumerateFileSystemInfos().Where(f=>!IsSecret(f.Name)&&(f.Attributes&FileAttributes.ReparsePoint)==0).OrderBy(f=>f.Name,StringComparer.OrdinalIgnoreCase).Take(300).Select(f=>((f.Attributes&FileAttributes.Directory)!=0?"DIR  ":"FILE ")+f.Name+(f is FileInfo fi?$"  ({fi.Length} bytes)":"")));
    }
    public string Search(string query) {
        if(string.IsNullOrWhiteSpace(query)||query.Length>200)throw new ArgumentException("Search term must be 1–200 characters.");
        var results=new List<string>();var queue=new Queue<string>();queue.Enqueue(Root);var visited=0;var files=0;
        while(queue.Count>0&&visited++<300&&files<800&&results.Count<150){
            foreach(var entry in new DirectoryInfo(queue.Dequeue()).EnumerateFileSystemInfos()){
                if(IsSecret(entry.Name)||(entry.Attributes&FileAttributes.ReparsePoint)!=0||entry.Name is "bin" or "obj" or "node_modules" or ".vs")continue;
                if(entry is DirectoryInfo){queue.Enqueue(entry.FullName);continue;}
                if(++files>800)break;
                if(entry is not FileInfo fi||fi.Length>250_000)continue;
                try{var rel=Path.GetRelativePath(Root,fi.FullName);var lines=Read(rel).Split('\n');for(var i=0;i<lines.Length&&results.Count<150;i++){if(lines[i].Contains(query,StringComparison.OrdinalIgnoreCase))results.Add($"{rel}:{i+1}: {J.Clip(lines[i].Trim(),250)}");}}
                catch(DecoderFallbackException){}catch(IOException){}catch(InvalidOperationException){}catch(UnauthorizedAccessException){}
            }
        }
        return results.Count==0?"No matching text in bounded search.":string.Join("\n",results);
    }
    private string Backup(string full) {
        // Backup names are generated, never supplied by the model.
        if(Directory.Exists(_backupRoot)&&(File.GetAttributes(_backupRoot)&FileAttributes.ReparsePoint)!=0)throw new UnauthorizedAccessException("Backup folder is a link.");
        Directory.CreateDirectory(_backupRoot);
        if((File.GetAttributes(_backupRoot)&FileAttributes.ReparsePoint)!=0)throw new UnauthorizedAccessException("Backup folder is a link.");
        var name=DateTime.UtcNow.ToString("yyyyMMdd-HHmmssfff")+"-"+Guid.NewGuid().ToString("N")[..8]+"-"+Path.GetFileName(full);
        var dest=Path.Combine(_backupRoot,name);File.Copy(full,dest,false);return dest;
    }
    public string Write(string relative,string content) {
        if(content.Length>200_000)throw new ArgumentException("Write exceeds limit.");
        var full=Resolve(relative);var parent=Path.GetDirectoryName(full)!;
        if(!Directory.Exists(parent))throw new DirectoryNotFoundException("Create parent folder first.");
        var backup=File.Exists(full)?Backup(full):null;
        var temp=Path.Combine(parent,".gemmadesk-tmp-"+Guid.NewGuid().ToString("N"));
        try {
            using(var fs=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            using(var sw=new StreamWriter(fs,Utf8))sw.Write(content);
            _=Resolve(relative);File.Move(temp,full,true);
        } finally {if(File.Exists(temp))File.Delete(temp);}
        return "Written "+relative+(backup is null?"":"; previous version: "+Path.GetRelativePath(Root,backup));
    }
    public string Replace(string relative,string oldText,string newText) {
        if(string.IsNullOrEmpty(oldText))throw new ArgumentException("Empty search text.");
        var current=Read(relative);int i=current.IndexOf(oldText,StringComparison.Ordinal);
        if(i<0||current.IndexOf(oldText,i+oldText.Length,StringComparison.Ordinal)>=0)throw new InvalidOperationException("The exact old text must match once.");
        return Write(relative,current[..i]+newText+current[(i+oldText.Length)..]);
    }
    public string MakeDir(string relative){var p=Resolve(relative);Directory.CreateDirectory(p);return "Folder created: "+relative;}
    public string Remove(string relative){var p=Resolve(relative);if(!File.Exists(p)||Directory.Exists(p))throw new InvalidOperationException("Only a single existing file can be removed.");var dest=Backup(p);File.Delete(Resolve(relative));return "Removed; recoverable backup: "+Path.GetRelativePath(Root,dest);}
    public string Move(string source,string destination){var a=Resolve(source);var b=Resolve(destination);if(!File.Exists(a))throw new FileNotFoundException(source);if(File.Exists(b)||Directory.Exists(b))throw new InvalidOperationException("Destination exists.");File.Move(a,b,false);return "Moved "+source+" to "+destination;}
}
