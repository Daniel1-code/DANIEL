using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DanCI.BOQ.Export.Csv;
using DanCI.BOQ.Export.Excel;
using DanCI.BOQ.Export.Pdf;

namespace DanCI.BOQ.Export
{
    /// <summary>Resultat d'un export : fichiers ecrits, et formats en echec (les autres sont livres quand meme).</summary>
    public sealed class ExportResult
    {
        public List<string> Files { get; } = new List<string>();
        public List<string> Errors { get; } = new List<string>();

        /// <summary>Points a signaler sans echec (ex. image de page de garde introuvable : document produit sans elle).</summary>
        public List<string> Warnings { get; } = new List<string>();
    }

    /// <summary>Maquette 3D + Excel + PDF + Word + Power BI + CSV bruts. Un format en echec n'empeche pas les autres.</summary>
    public static class BoqExporter
    {
        public static ExportResult ExportAll(ExportContext ctx, string folder, string stem)
        {
            var result = new ExportResult();
            Directory.CreateDirectory(folder);
            string basePath = Path.Combine(folder, stem);
            foreach (string missingImage in ctx.Cover?.MissingFiles() ?? Enumerable.Empty<string>())
            {
                result.Warnings.Add("Image de page de garde introuvable (document produit sans elle) : " + missingImage);
            }

            // Maquette 3D interactive (HTML autonome) : ecrite AVANT le classeur, qui y renvoie par ses liens « Voir en 3D ».
            ctx.Viewer3DFileName = null;
            if (DanCI.BOQ.Export.Viewer3D.BoqViewer3DWriter.CanWrite(ctx))
            {
                string viewer = basePath + "_BOQ_3D.html";
                Try(result, viewer, p => DanCI.BOQ.Export.Viewer3D.BoqViewer3DWriter.Write(ctx, p), "Maquette 3D");
                if (result.Files.Contains(viewer)) ctx.Viewer3DFileName = Path.GetFileName(viewer);
            }
            Try(result, basePath + "_BOQ.xlsx", p => BoqWorkbookWriter.Write(ctx, p), "Excel");
            string missing = MissingPdfComponents();
            if (missing != null)
            {
                result.Errors.Add("PDF : " + missing);
            }
            else
            {
                Try(result, basePath + "_BOQ.pdf", p => BoqPdfWriter.Write(ctx, p), "PDF");
            }
            // Devis Word (.docx), modifiable : memes donnees que le PDF.
            Try(result, basePath + "_Devis.docx", p => DanCI.BOQ.Export.Word.BoqWordWriter.Write(ctx, p), "Word");
            // Planning pour MS Project / Primavera P6 (XML MSPDI).
            if (ctx.WorkPlan != null && ctx.WorkPlan.Tasks.Count > 0)
                Try(result, basePath + "_Planning_MSProject.xml", p => DanCI.BOQ.Core.Planning.MsProjectXmlWriter.WriteFile(p, ctx.WorkPlan,
                    ctx.Configuration?.Planning, ctx.ProjectTitle, ctx.Boq.Currency.ToString()), "Planning MS Project");
            // Donnees pour Power BI : tableaux Excel nommes, sans mise en forme ni formule.
            Try(result, basePath + "_PowerBI.xlsx", p => PowerBiWorkbook.Write(ctx, p), "Power BI");
            // Carnet des pieces (0.223.0) : seulement si des pieces ont ete lues dans Revit.
            if (RoomBookWorkbook.CanWrite(ctx))
                Try(result, basePath + "_Carnet_pieces.xlsx", p => RoomBookWorkbook.Write(ctx, p), "Carnet des pièces");
            // Export façon Roombook (0.224.0) : Roombook, Areabook, Buildingbook ; seulement avec des pieces.
            if (RoombookStyleWorkbook.CanWrite(ctx))
                Try(result, basePath + "_Roombook.xlsx", p => RoombookStyleWorkbook.Write(ctx, p), "Roombook");
            // Ferraillage reel (0.228.0) : seulement si des armatures sont modelisees dans Revit.
            if (BarScheduleWorkbook.CanWrite(ctx))
                Try(result, basePath + "_Ferraillage.xlsx", p => BarScheduleWorkbook.Write(ctx, p), "Ferraillage");
            // CSV bruts pour d'autres outils : virgule, point decimal.
            Try(result, basePath + "_BOQ_lignes_brut.csv", p => BoqLinesCsvWriter.WriteFile(p, ctx.Boq, CsvFormat.Invariant), "CSV lignes");
            Try(result, basePath + "_metre_brut.csv", p => QuantityCsvWriter.WriteFile(p, ctx.Quantities, CsvFormat.Invariant), "CSV métré");
            return result;
        }

        /// <summary>Fichiers distribues a part (paquet « composants PDF ») ; message explicite s'ils manquent.</summary>
        public static readonly string[] PdfComponents = { "questpdf_skia.dll", "questpdf_fonts_lato.br" };

        public static string MissingPdfComponents()
        {
            if (!OperatingSystem.IsWindows())
            {
                return null; // hors Windows (tests), QuestPDF trouve ses natifs dans runtimes/
            }
            string dir = Path.GetDirectoryName(typeof(QuestPDF.Settings).Assembly.Location) ?? string.Empty;
            // A cote de QuestPDF.dll (paquet DanCI) ou dans runtimes\win-x64\native (disposition NuGet standard).
            string native = Path.Combine(dir, "runtimes", "win-x64", "native");
            string[] absent = PdfComponents
                .Where(f => !File.Exists(Path.Combine(dir, f)) && !File.Exists(Path.Combine(native, f)))
                .ToArray();
            return absent.Length == 0
                ? null
                : "composants PDF non installés (" + string.Join(", ", absent) + "). Installez une fois les deux paquets " +
                  "« Composants PDF » (ETAPE2 et ETAPE3, Installer.cmd de chacun). L'Excel et les CSV sont livrés.";
        }

        private static void Try(ExportResult result, string path, Action<string> write, string label)
        {
            try
            {
                write(path);
                result.Files.Add(path);
            }
            catch (Exception ex)
            {
                result.Errors.Add(label + " : " + ex.GetType().Name + " — " + ex.Message);
            }
        }
    }
}
