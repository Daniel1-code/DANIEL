using System.IO;
using System.Linq;
using DanCI.BOQ.Core.Video;
using Xunit;

namespace DanCI.BOQ.Tests
{
    public class AviReaderTests
    {
        [Fact]
        public void Relit_la_video_ecrite_cadence_taille_et_images()
        {
            var ms = new MemoryStream();
            var frames = Enumerable.Range(1, 5).Select(i => Enumerable.Range(0, 100 + i).Select(b => (byte)(b + i)).ToArray()).ToList();
            var w = new AviWriter(ms, 640, 360, 12);
            foreach (var f in frames) w.AddFrame(f);
            w.Close();
            AviReader r = AviReader.Read(new MemoryStream(ms.ToArray()));
            Assert.Equal(640, r.Width);
            Assert.Equal(360, r.Height);
            Assert.Equal(12, r.Fps);
            Assert.Equal(frames.Count, r.Frames.Count);
            for (int i = 0; i < frames.Count; i++) Assert.Equal(frames[i], r.Frames[i]);
        }
    }
}
