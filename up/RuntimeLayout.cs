using System;
using System.IO;
using System.Linq;

namespace XivMediaPlayer;

internal static class RuntimeLayout {
    internal static string DirectoryFor(string configDir) => Path.Combine(configDir,"Dependencies");

    // Only import standalone executables from this plugin. Never walk a Deno dependency
    // tree, follow a link, or restore credentials from an older installation.
    internal static void ImportLegacyTools(string pluginDir,string destination,Action<string> warn){
        var root=Directory.GetParent(pluginDir);
        if(root==null||!root.Name.Equals("XivCircleStudio",StringComparison.OrdinalIgnoreCase))return;
        var marker=Path.Combine(destination,".studio-tools-migrated");
        if(File.Exists(marker))return;
        try{
            Directory.CreateDirectory(destination);
            var candidates=root.EnumerateDirectories()
                .Where(d=>(d.Attributes&FileAttributes.ReparsePoint)==0&&Version.TryParse(d.Name,out var v)&&v<=new Version(0,4,0,0))
                .OrderByDescending(d=>Version.Parse(d.Name)).ToArray();
            foreach(string name in new[]{"yt-dlp.exe","deno.exe"}){
                string target=Path.Combine(destination,name);
                if(File.Exists(target))continue;
                foreach(var folder in candidates){
                    var source=new FileInfo(Path.Combine(folder.FullName,name));
                    if(!source.Exists||(source.Attributes&FileAttributes.ReparsePoint)!=0||source.Length<1024)continue;
                    string tmp=target+"."+Guid.NewGuid().ToString("N")+".tmp";
                    try{
                        using(var input=source.OpenRead()){
                            if(input.ReadByte()!=77||input.ReadByte()!=90)continue;
                            input.Position=0;
                            using var output=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None);
                            input.CopyTo(output);
                        }
                        File.Move(tmp,target);
                        break;
                    }finally{if(File.Exists(tmp))File.Delete(tmp);}
                }
            }
            File.WriteAllText(marker,"1");
        }catch(Exception e) when(e is IOException or UnauthorizedAccessException){
            warn("Legacy tool import skipped: "+e.Message);
        }
    }
}
