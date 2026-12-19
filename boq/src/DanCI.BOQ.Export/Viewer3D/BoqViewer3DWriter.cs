using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using DanCI.BOQ.Core.Model;

namespace DanCI.BOQ.Export.Viewer3D
{
    /// <summary>
    /// Maquette 3D interactive : UN fichier HTML autonome (aucun internet, aucun Revit) avec le batiment en 3D
    /// et le BOQ. Clic sur une ligne : ses elements s'allument ; clic sur un element : ses lignes du BOQ.
    /// Lien direct depuis Excel : fichier.html#L=code (et &amp;N=niveau en BOQ par niveau).
    /// Les formes sont quantifiees sur 16 bits dans la boite du modele (precision ~ etendue / 65 535).
    /// </summary>
    public static class BoqViewer3DWriter
    {
        public const string TemplateResource = "DanCI.BOQ.Export.viewer3d.html";
        private const string DataMarker = "/*__DANCI_DATA__*/null";

        /// <summary>Vrai si le contexte contient au moins une ligne reliee a une forme 3D.</summary>
        public static bool CanWrite(ExportContext ctx) =>
            ctx?.Boq != null && ctx.Geometry != null && ctx.Geometry.Elements.Count > 0 &&
            ctx.Boq.AllLines.Any(l => l.Contributions.Any(c => ctx.Geometry.Elements.ContainsKey(ModelGeometry.KeyOf(c.Element))));

        public static void Write(ExportContext ctx, string path)
        {
            string html = Build(ctx);
            File.WriteAllText(path, html, new UTF8Encoding(false));
        }

        public static string Build(ExportContext ctx)
        {
            if (!CanWrite(ctx)) throw new InvalidOperationException("Aucune forme 3D reliée au BOQ : maquette 3D non produite.");
            string template;
            using (Stream st = typeof(BoqViewer3DWriter).Assembly.GetManifestResourceStream(TemplateResource))
            {
                if (st == null) throw new InvalidOperationException("Modèle de la maquette 3D absent de l'extension.");
                using (var rd = new StreamReader(st, Encoding.UTF8)) template = rd.ReadToEnd();
            }
            string json = PayloadJson(ctx);
            // Dans un <script>, « </ » fermerait la balise : on l'echappe (JSON reste valide).
            json = json.Replace("</", "<\\/");
            int at = template.IndexOf(DataMarker, StringComparison.Ordinal);
            if (at < 0) throw new InvalidOperationException("Modèle de la maquette 3D invalide.");
            return template.Substring(0, at) + json + template.Substring(at + DataMarker.Length);
        }

        /// <summary>Donnees de la page (JSON) : projet, niveaux, elements (formes quantifiees), lignes du BOQ.</summary>
        public static string PayloadJson(ExportContext ctx)
        {
            BoqResult boq = ctx.Boq;
            ModelGeometry geo = ctx.Geometry;
            var fr = CultureInfo.GetCultureInfo("fr-FR");

            // Elements du BOQ qui ont une forme, dans l'ordre de premiere apparition (stable).
            var order = new List<string>();
            var index = new Dictionary<string, int>(StringComparer.Ordinal);
            var info = new Dictionary<string, ElementQuantity>(StringComparer.Ordinal);
            foreach (BoqLine line in boq.AllLines)
            {
                foreach (LineContribution c in line.Contributions)
                {
                    string k = ModelGeometry.KeyOf(c.Element);
                    if (!geo.Elements.ContainsKey(k) || index.ContainsKey(k)) continue;
                    index[k] = order.Count;
                    order.Add(k);
                    info[k] = c.Element;
                }
            }

            // Boite du modele (quantification commune).
            double minX = double.MaxValue, minY = double.MaxValue, minZ = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue, maxZ = double.MinValue;
            foreach (string k in order)
            {
                List<double> p = geo.Elements[k].Positions;
                for (int i = 0; i + 2 < p.Count; i += 3)
                {
                    if (p[i] < minX) minX = p[i]; if (p[i] > maxX) maxX = p[i];
                    if (p[i + 1] < minY) minY = p[i + 1]; if (p[i + 1] > maxY) maxY = p[i + 1];
                    if (p[i + 2] < minZ) minZ = p[i + 2]; if (p[i + 2] > maxZ) maxZ = p[i + 2];
                }
            }
            double sx = Math.Max(maxX - minX, 1e-6), sy = Math.Max(maxY - minY, 1e-6), sz = Math.Max(maxZ - minZ, 1e-6);

            // Sommets dedoublonnes par element (indices locaux < 65 536 : un element plafonne a 6 000 triangles).
            var verts = new List<ushort>();
            var idx = new List<ushort>();
            var elements = new List<object>();
            int simplified = 0;
            foreach (string k in order)
            {
                ElementGeometry g = geo.Elements[k];
                ElementQuantity q = info[k];
                if (g.Simplified) simplified++;
                int v0 = verts.Count / 3, i0 = idx.Count;
                var local = new Dictionary<long, int>();
                List<double> p = g.Positions;
                int localCount = 0;
                for (int i = 0; i + 2 < p.Count && localCount < 65535; i += 3)
                {
                    ushort qx = Q(p[i], minX, sx), qy = Q(p[i + 1], minY, sy), qz = Q(p[i + 2], minZ, sz);
                    long key = ((long)qx << 32) | ((long)qy << 16) | qz;
                    if (!local.TryGetValue(key, out int li))
                    {
                        li = localCount++;
                        local[key] = li;
                        verts.Add(qx); verts.Add(qy); verts.Add(qz);
                    }
                    idx.Add((ushort)li);
                }
                // Triangles complets seulement.
                int extra = (idx.Count - i0) % 3;
                if (extra > 0) idx.RemoveRange(idx.Count - extra, extra);
                string type = string.IsNullOrWhiteSpace(q.TypeName) ? q.Family : (string.IsNullOrWhiteSpace(q.Family) ? q.TypeName : q.Family + " : " + q.TypeName);
                elements.Add(new object[]
                {
                    v0, verts.Count / 3 - v0, i0, idx.Count - i0,
                    string.IsNullOrWhiteSpace(g.Color) ? "#C8CDD6" : g.Color,
                    q.CategoryLabel ?? q.Category ?? string.Empty,
                    type ?? string.Empty,
                    q.Level ?? string.Empty,
                    q.ElementId,
                    q.SourceDocument ?? string.Empty,
                    g.Simplified ? 1 : 0,
                    g.IsSpace ? 1 : 0
                });
            }

            // Lignes du BOQ, dans l'ordre des lots.
            var lines = new List<object>();
            int withoutShape = 0;
            foreach (BoqLotResult lot in boq.Lots)
            {
                foreach (BoqLine line in lot.Lines)
                {
                    var ids = new SortedSet<int>();
                    foreach (LineContribution c in line.Contributions)
                    {
                        if (index.TryGetValue(ModelGeometry.KeyOf(c.Element), out int ei)) ids.Add(ei);
                        else withoutShape++;
                    }
                    lines.Add(new
                    {
                        c = line.Code,
                        l = lot.Code,
                        g = line.Group ?? string.Empty,
                        d = line.DesignationWithDerived ?? line.Designation ?? string.Empty,
                        u = line.Unit.Symbol(),
                        q = (double)line.Quantity,
                        p = line.UnitPrice.HasValue ? (double?)(double)line.UnitPrice.Value : null,
                        a = line.Amount.HasValue ? (double?)(double)line.Amount.Value : null,
                        e = ids.ToArray(),
                        r = line.Reliability == Reliability.Estimated ? 1 : 0
                    });
                }
            }

            var lots = boq.Lots.Select(l => new { c = l.Code, d = l.Designation ?? string.Empty, t = l.Trade ?? Trades.Of(l.Code), col = DanCI.BOQ.Core.Dashboard.Palette.ForLot(l.Code) }).ToList();
            var levels = (ctx.LevelOrder ?? new string[0]).Where(n => order.Any(k => info[k].Level == n))
                .Select(n => new { n, lab = DanCI.BOQ.Core.Engine.LevelBreakdown.Label(n, ctx.LevelElevations) }).ToList();

            byte[] vb = new byte[verts.Count * 2];
            Buffer.BlockCopy(verts.ToArray(), 0, vb, 0, vb.Length);
            byte[] ib = new byte[idx.Count * 2];
            Buffer.BlockCopy(idx.ToArray(), 0, ib, 0, ib.Length);
            if (!BitConverter.IsLittleEndian) throw new PlatformNotSupportedException("Maquette 3D : processeur big-endian non pris en charge.");

            var payload = new
            {
                v = 1,
                title = ctx.ProjectTitle ?? string.Empty,
                client = ctx.Project?.Client ?? string.Empty,
                company = ctx.Company?.DisplayShort ?? string.Empty,
                date = ctx.GeneratedAt.ToString("dd/MM/yyyy HH:mm", fr),
                cur = boq.Currency.ToString(),
                ht = (double)boq.TotalExcludingVat,
                ttc = (double)boq.TotalIncludingVat,
                complete = boq.IsComplete,
                notice = ctx.LicenseNotice ?? string.Empty,
                licensee = ctx.LicensedTo ?? string.Empty,
                box = new[] { minX, minY, minZ, sx, sy, sz },
                verts = Convert.ToBase64String(vb),
                idx = Convert.ToBase64String(ib),
                el = elements,
                lots,
                levels,
                lines,
                simplified,
                noShape = withoutShape,
                warn = ctx.Geometry.Warnings.Take(20).ToArray()
            };
            return JsonSerializer.Serialize(payload, new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        }

        private static ushort Q(double v, double min, double span)
        {
            double t = (v - min) / span * 65535.0;
            if (t < 0) t = 0;
            if (t > 65535) t = 65535;
            return (ushort)Math.Round(t);
        }

        /// <summary>Adresse a mettre dans la cellule Excel : fichier + ligne (+ niveau).</summary>
        public static string LinkFor(string fileName, string lineCode, string level = null) =>
            fileName + "#L=" + Uri.EscapeDataString(lineCode ?? string.Empty) +
            (string.IsNullOrEmpty(level) ? string.Empty : "&N=" + Uri.EscapeDataString(level));
    }
}
