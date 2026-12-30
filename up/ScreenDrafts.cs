using System.Collections.Generic;
using System.Linq;
using XivMediaPlayer.Networking.Models;

namespace XivMediaPlayer
{
    // Framework thread only. Never reconstruct drafts from the persistent placement cache.
    internal sealed class ScreenDrafts
    {
        private readonly HashSet<string> pending = new();
        private readonly HashSet<string> saving = new();
        internal void Add(string id) => pending.Add(id);
        internal bool Contains(string id) => id != null && pending.Contains(id);
        internal bool IsSaving(string id) => id != null && saving.Contains(id);
        internal bool BeginSave(string id) => Contains(id) && saving.Add(id);
        internal void EndSave(string id) => saving.Remove(id);
        internal void Remove(string id) { pending.Remove(id); saving.Remove(id); }
        internal void Clear() { pending.Clear(); saving.Clear(); }

        internal void Reconcile(string key, IEnumerable<TvPlacement> local, List<TvPlacement> snapshot)
        {
            foreach (var tv in snapshot.Where(t => t.LocationKey == key))
                pending.Remove(tv.Id);
            foreach (var tv in local)
                if (tv.LocationKey == key && Contains(tv.Id))
                    snapshot.Add(tv);
        }
    }
}
