using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DanCI.BOQ.Core.Video;

namespace DanCI.BOQ.VideoConvert
{
    /// <summary>
    /// DanCI.BOQ.VideoConvert.exe &lt;entree.avi&gt; &lt;sortie.mp4&gt;
    /// Code de sortie 0 : MP4 ecrit ; autre : echec (message sur la sortie d'erreur), l'AVI reste intact.
    /// </summary>
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            if (args.Length != 2)
            {
                Console.Error.WriteLine("Usage : DanCI.BOQ.VideoConvert <entree.avi> <sortie.mp4>");
                return 2;
            }
            string tmp = args[1] + ".partiel";
            try
            {
                AviReader avi = AviReader.Read(args[0]);
                using (var mp4 = new Mp4Encoder(tmp, avi.Width, avi.Height, avi.Fps))
                {
                    foreach (byte[] jpeg in avi.Frames) mp4.AddFrame(Decode(jpeg, mp4.Width, mp4.Height));
                    mp4.Finish();
                }
                if (!File.Exists(tmp) || new FileInfo(tmp).Length == 0) throw new IOException("fichier MP4 vide");
                if (File.Exists(args[1])) File.Delete(args[1]);
                File.Move(tmp, args[1]);
                Console.WriteLine("MP4 : " + avi.Frames.Count + " images, " + avi.Fps + " images/s");
                return 0;
            }
            catch (Exception ex)
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                Console.Error.WriteLine(ex.GetType().Name + " : " + ex.Message);
                return 1;
            }
        }

        /// <summary>JPEG -> pixels BGRA 32 bits, recadres a la taille de la video (dimensions paires exigees par H.264).</summary>
        private static byte[] Decode(byte[] jpeg, int width, int height)
        {
            var decoder = new JpegBitmapDecoder(new MemoryStream(jpeg), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            BitmapSource src = new FormatConvertedBitmap(decoder.Frames[0], PixelFormats.Bgra32, null, 0);
            var pixels = new byte[width * height * 4];
            int w = Math.Min(width, src.PixelWidth), h = Math.Min(height, src.PixelHeight);
            src.CopyPixels(new System.Windows.Int32Rect(0, 0, w, h), pixels, width * 4, 0);
            return pixels;
        }
    }

    /// <summary>
    /// Encodeur MP4 H.264 par le « Sink Writer » de Media Foundation. Appels par position dans la
    /// table des methodes COM (ordre verifie sur les en-tetes mfobjects.h / mfreadwrite.h).
    /// </summary>
    internal sealed unsafe class Mp4Encoder : IDisposable
    {
        private static readonly Guid MF_MT_MAJOR_TYPE = new Guid(0x48eba18e, 0xf8c9, 0x4687, 0xbf, 0x11, 0x0a, 0x74, 0xc9, 0xf9, 0x6a, 0x8f);
        private static readonly Guid MF_MT_SUBTYPE = new Guid(0xf7e34c9a, 0x42e8, 0x4714, 0xb7, 0x4b, 0xcb, 0x29, 0xd7, 0x2c, 0x35, 0xe5);
        private static readonly Guid MF_MT_AVG_BITRATE = new Guid(0x20332624, 0xfb0d, 0x4d9e, 0xbd, 0x0d, 0xcb, 0xf6, 0x78, 0x6c, 0x10, 0x2e);
        private static readonly Guid MF_MT_INTERLACE_MODE = new Guid(0xe2724bb8, 0xe676, 0x4806, 0xb4, 0xb2, 0xa8, 0xd6, 0xef, 0xb4, 0x4c, 0xcd);
        private static readonly Guid MF_MT_FRAME_SIZE = new Guid(0x1652c33d, 0xd6b2, 0x4012, 0xb8, 0x34, 0x72, 0x03, 0x08, 0x49, 0xa3, 0x7d);
        private static readonly Guid MF_MT_FRAME_RATE = new Guid(0xc459a2e8, 0x3d2c, 0x4e44, 0xb1, 0x32, 0xfe, 0xe5, 0x15, 0x6c, 0x7b, 0xb0);
        private static readonly Guid MF_MT_PIXEL_ASPECT_RATIO = new Guid(0xc6376a1e, 0x8d0a, 0x4027, 0xbe, 0x45, 0x6d, 0x9a, 0x0a, 0xd3, 0x9b, 0xb6);
        private static readonly Guid MF_MT_DEFAULT_STRIDE = new Guid(0x644b4e48, 0x1e02, 0x4516, 0xb0, 0xeb, 0xc0, 0x1c, 0xa9, 0xd4, 0x9a, 0xc6);
        private static readonly Guid MFMediaType_Video = new Guid(0x73646976, 0x0000, 0x0010, 0x80, 0x00, 0x00, 0xaa, 0x00, 0x38, 0x9b, 0x71);
        private static readonly Guid MFVideoFormat_H264 = new Guid(0x34363248, 0x0000, 0x0010, 0x80, 0x00, 0x00, 0xaa, 0x00, 0x38, 0x9b, 0x71);
        private static readonly Guid MFVideoFormat_RGB32 = new Guid(0x00000016, 0x0000, 0x0010, 0x80, 0x00, 0x00, 0xaa, 0x00, 0x38, 0x9b, 0x71);
        private const uint MF_VERSION = 0x00020070;
        private const uint MFVideoInterlace_Progressive = 2;

        [DllImport("ole32.dll")] private static extern int CoInitializeEx(IntPtr reserved, uint coInit);
        [DllImport("mfplat.dll")] private static extern int MFStartup(uint version, uint flags);
        [DllImport("mfplat.dll")] private static extern int MFShutdown();
        [DllImport("mfplat.dll")] private static extern int MFCreateMediaType(out IntPtr type);
        [DllImport("mfplat.dll")] private static extern int MFCreateSample(out IntPtr sample);
        [DllImport("mfplat.dll")] private static extern int MFCreateMemoryBuffer(uint maxLength, out IntPtr buffer);
        [DllImport("mfreadwrite.dll", CharSet = CharSet.Unicode)]
        private static extern int MFCreateSinkWriterFromURL(string url, IntPtr byteStream, IntPtr attributes, out IntPtr writer);

        private IntPtr writer;
        private uint stream;
        private long frameIndex;
        private readonly long frameDuration; // en 100 ns
        private bool started, finished;

        public int Width { get; }
        public int Height { get; }

        public Mp4Encoder(string path, int width, int height, int fps)
        {
            // H.264 : dimensions paires.
            Width = Math.Max(2, width & ~1);
            Height = Math.Max(2, height & ~1);
            fps = Math.Max(1, Math.Min(60, fps));
            frameDuration = 10_000_000L / fps;
            CoInitializeEx(IntPtr.Zero, 0x2); // appartement unique (fil principal STA)
            Check(MFStartup(MF_VERSION, 0), "MFStartup");
            started = true;
            if (File.Exists(path)) File.Delete(path);
            Check(MFCreateSinkWriterFromURL(path, IntPtr.Zero, IntPtr.Zero, out writer), "création du fichier MP4");

            long bitrate = Math.Max(1_500_000L, Math.Min(16_000_000L, (long)Width * Height * fps / 6));
            ulong size = ((ulong)(uint)Width << 32) | (uint)Height;
            ulong rate = ((ulong)(uint)fps << 32) | 1u;
            ulong aspect = (1UL << 32) | 1u;

            IntPtr outType = CreateType();
            try
            {
                SetGuid(outType, MF_MT_MAJOR_TYPE, MFMediaType_Video);
                SetGuid(outType, MF_MT_SUBTYPE, MFVideoFormat_H264);
                SetUInt32(outType, MF_MT_AVG_BITRATE, (uint)bitrate);
                SetUInt32(outType, MF_MT_INTERLACE_MODE, MFVideoInterlace_Progressive);
                SetUInt64(outType, MF_MT_FRAME_SIZE, size);
                SetUInt64(outType, MF_MT_FRAME_RATE, rate);
                SetUInt64(outType, MF_MT_PIXEL_ASPECT_RATIO, aspect);
                uint index;
                Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint*, int>)Vt(writer, 3))(writer, outType, &index), "AddStream");
                stream = index;
            }
            finally { Release(outType); }

            IntPtr inType = CreateType();
            try
            {
                SetGuid(inType, MF_MT_MAJOR_TYPE, MFMediaType_Video);
                SetGuid(inType, MF_MT_SUBTYPE, MFVideoFormat_RGB32);
                SetUInt32(inType, MF_MT_INTERLACE_MODE, MFVideoInterlace_Progressive);
                SetUInt64(inType, MF_MT_FRAME_SIZE, size);
                SetUInt64(inType, MF_MT_FRAME_RATE, rate);
                SetUInt64(inType, MF_MT_PIXEL_ASPECT_RATIO, aspect);
                SetUInt32(inType, MF_MT_DEFAULT_STRIDE, (uint)(Width * 4)); // lignes de haut en bas (sinon image renversee)
                Check(((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr, IntPtr, int>)Vt(writer, 4))(writer, stream, inType, IntPtr.Zero), "SetInputMediaType");
            }
            finally { Release(inType); }
            Check(((delegate* unmanaged[Stdcall]<IntPtr, int>)Vt(writer, 5))(writer), "BeginWriting");
        }

        /// <summary>Une image BGRA de Width x Height pixels, lignes de haut en bas.</summary>
        public void AddFrame(byte[] bgra)
        {
            int length = Width * Height * 4;
            if (bgra == null || bgra.Length < length) throw new ArgumentException("image de taille inattendue");
            Check(MFCreateMemoryBuffer((uint)length, out IntPtr buffer), "MFCreateMemoryBuffer");
            IntPtr sample = IntPtr.Zero;
            try
            {
                byte* data; uint max, cur;
                Check(((delegate* unmanaged[Stdcall]<IntPtr, byte**, uint*, uint*, int>)Vt(buffer, 3))(buffer, &data, &max, &cur), "Lock");
                Marshal.Copy(bgra, 0, (IntPtr)data, length);
                Check(((delegate* unmanaged[Stdcall]<IntPtr, int>)Vt(buffer, 4))(buffer), "Unlock");
                Check(((delegate* unmanaged[Stdcall]<IntPtr, uint, int>)Vt(buffer, 6))(buffer, (uint)length), "SetCurrentLength");
                Check(MFCreateSample(out sample), "MFCreateSample");
                Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)Vt(sample, 42))(sample, buffer), "AddBuffer");
                Check(((delegate* unmanaged[Stdcall]<IntPtr, long, int>)Vt(sample, 36))(sample, frameIndex * frameDuration), "SetSampleTime");
                Check(((delegate* unmanaged[Stdcall]<IntPtr, long, int>)Vt(sample, 38))(sample, frameDuration), "SetSampleDuration");
                Check(((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr, int>)Vt(writer, 6))(writer, stream, sample), "WriteSample");
                frameIndex++;
            }
            finally
            {
                Release(sample);
                Release(buffer);
            }
        }

        public void Finish()
        {
            if (finished || writer == IntPtr.Zero) return;
            finished = true;
            Check(((delegate* unmanaged[Stdcall]<IntPtr, int>)Vt(writer, 11))(writer), "Finalize");
        }

        public void Dispose()
        {
            Release(writer);
            writer = IntPtr.Zero;
            if (started) { MFShutdown(); started = false; }
        }

        // ------------------------------------------------------------ COM
        private static IntPtr Vt(IntPtr obj, int slot) => (*(IntPtr**)obj)[slot];

        private static void Release(IntPtr obj)
        {
            if (obj != IntPtr.Zero) ((delegate* unmanaged[Stdcall]<IntPtr, uint>)Vt(obj, 2))(obj);
        }

        private static IntPtr CreateType()
        {
            Check(MFCreateMediaType(out IntPtr t), "MFCreateMediaType");
            return t;
        }

        // IMFAttributes : SetUINT32 = 21, SetUINT64 = 22, SetGUID = 24.
        private static void SetUInt32(IntPtr attrs, Guid key, uint value) =>
            Check(((delegate* unmanaged[Stdcall]<IntPtr, Guid*, uint, int>)Vt(attrs, 21))(attrs, &key, value), "SetUINT32");

        private static void SetUInt64(IntPtr attrs, Guid key, ulong value) =>
            Check(((delegate* unmanaged[Stdcall]<IntPtr, Guid*, ulong, int>)Vt(attrs, 22))(attrs, &key, value), "SetUINT64");

        private static void SetGuid(IntPtr attrs, Guid key, Guid value) =>
            Check(((delegate* unmanaged[Stdcall]<IntPtr, Guid*, Guid*, int>)Vt(attrs, 24))(attrs, &key, &value), "SetGUID");

        private static void Check(int hr, string step)
        {
            if (hr < 0) throw new COMException("Media Foundation : échec de " + step + " (0x" + hr.ToString("X8") + ")", hr);
        }
    }
}
