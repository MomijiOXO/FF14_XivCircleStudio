using System;
using System.Threading.Tasks;

namespace MediaPlayerCore.YtDlp;

// Startup, multiple screens and manual refresh share a single install attempt.
internal sealed class BinaryInstall {
    private readonly object gate = new();
    private Task<bool>? current;
    public bool Running { get { lock(gate)return current is { IsCompleted:false }; } }

    internal Task<bool> RunAsync(Func<bool> ready, Func<Task> download){
        lock(gate){
            if(current is { IsCompleted:false })return current;
            if(ready())return Task.FromResult(true);
            return current=Install(ready,download);
        }
    }
    private static async Task<bool> Install(Func<bool> ready, Func<Task> download){
        for(int i=0;i<3;i++){
            if(i>0)await Task.Delay(i*1000).ConfigureAwait(false);
            if(ready())return true;
            await download().ConfigureAwait(false);
            if(ready())return true;
        }
        return false;
    }
}
