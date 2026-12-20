using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace DanCI.BOQ.Core.Video
{
    /// <summary>Lecture d'une video AVI Motion-JPEG (celle d'AviWriter) : cadence, taille, images JPEG.</summary>
    public sealed class AviReader
    {
        public int Width { get; private set; }
        public int Height { get; private set; }
        public int Fps { get; private set; } = 10;
        public List<byte[]> Frames { get; } = new List<byte[]>();

        public static AviReader Read(string path)
        {
            using (var s = File.OpenRead(path)) return Read(s);
        }

        public static AviReader Read(Stream stream)
        {
            var r = new AviReader();
            var br = new BinaryReader(stream, Encoding.ASCII, true);
            if (Four(br) != "RIFF") throw new InvalidDataException("Fichier AVI invalide (RIFF absent).");
            br.ReadInt32();
            if (Four(br) != "AVI ") throw new InvalidDataException("Fichier AVI invalide (type AVI absent).");
            r.Walk(br, stream.Length);
            if (r.Frames.Count == 0) throw new InvalidDataException("Aucune image dans la vidéo.");
            return r;
        }

        private void Walk(BinaryReader br, long end)
        {
            Stream s = br.BaseStream;
            while (s.Position + 8 <= end)
            {
                string id = Four(br);
                long size = br.ReadUInt32();
                long next = s.Position + size + (size & 1);
                if (size > end - s.Position) break; // fichier tronque (enregistrement interrompu) : on garde ce qui a ete lu
                if (id == "LIST")
                {
                    Four(br); // hdrl, strl, movi...
                    Walk(br, s.Position + size - 4);
                }
                else if (id == "avih" && size >= 40)
                {
                    int usPerFrame = br.ReadInt32();
                    if (usPerFrame > 0) Fps = Math.Max(1, (int)Math.Round(1000000.0 / usPerFrame));
                    br.ReadBytes(28);
                    Width = br.ReadInt32();
                    Height = br.ReadInt32();
                }
                else if (id.Length == 4 && id.EndsWith("dc", StringComparison.Ordinal) && size > 0)
                {
                    Frames.Add(br.ReadBytes((int)size));
                }
                s.Position = Math.Min(next, end);
            }
        }

        private static string Four(BinaryReader br) => Encoding.ASCII.GetString(br.ReadBytes(4));
    }
}
