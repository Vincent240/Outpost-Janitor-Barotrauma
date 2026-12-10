// Compile-time stand-ins used only to build a local reference assembly of the game's
// open source client code. Never shipped with the mod.
using System;
namespace ICSharpCode.Decompiler.Util
{
    public static class CollectionExtensions
    {
        public static void SortBy<T, TKey>(this System.Collections.Generic.List<T> list, Func<T, TKey> keySelector)
            => list.Sort((a, b) => System.Collections.Generic.Comparer<TKey>.Default.Compare(keySelector(a), keySelector(b)));
    }
}
namespace NVorbis
{
    public class VorbisReader : IDisposable
    {
        public VorbisReader(string fileName) { }
        public VorbisReader(System.IO.Stream stream, bool closeStreamOnDispose = true) { }
        public int Channels { get; }
        public int SampleRate { get; }
        public TimeSpan TotalTime { get; }
        public long TotalSamples { get; }
        public long DecodedPosition { get; set; }
        public int ReadSamples(float[] buffer, int offset, int count) => 0;
        public void Dispose() { }
    }
}
namespace Barotrauma
{
    public static class AssemblyDecompiler
    {
        public static void OpenDecompilePopup(string assemblyPath) { }
    }
}
