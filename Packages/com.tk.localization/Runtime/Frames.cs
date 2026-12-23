using System;
using System.Threading.Tasks;
using UnityEngine;

namespace TK.Localization
{
    /// <summary>Waits by asking each frame, not in an operation's own callback, where Unity refuses a synchronous load.</summary>
    internal static class Frames
    {
        public static async Task UntilAsync(Func<bool> done)
        {
            var playing = Application.isPlaying;
            while (!done())
            {
                await Task.Yield();
                // Play has ended in the editor: go no further, or Edit mode's own locale would be changed.
                if (playing && !Application.isPlaying) throw new OperationCanceledException();
            }
        }
    }
}
