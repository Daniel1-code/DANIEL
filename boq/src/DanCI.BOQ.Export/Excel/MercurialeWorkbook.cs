using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using ClosedXML.Excel;
using DanCI.BOQ.Core.Pricing;

namespace DanCI.BOQ.Export.Excel
{
    /// <summary>Lecture d'une mercuriale Excel (toutes les feuilles) ou CSV, en texte brut pour le rapprochement.</summary>
    public static class MercurialeWorkbook
    {
        public static MercurialeTable Read(string path, out string problem)
        {
            string name = Path.GetFileNameWithoutExtension(path);
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".csv" || ext == ".txt")
            {
                byte[] bytes = File.ReadAllBytes(path);
                string text;
                try { text = new UTF8Encoding(false, true).GetString(bytes); }
                catch (DecoderFallbackException) { text = Encoding.Latin1.GetString(bytes); } // CSV d'Excel francais (Windows-1252)
                return Mercuriale.ReadCsv(text, name, out problem);
            }
            var sheets = new List<KeyValuePair<string, IList<string[]>>>();
            using (var wb = new XLWorkbook(path))
            {
                foreach (IXLWorksheet ws in wb.Worksheets)
                {
                    IXLRange used = ws.RangeUsed();
                    if (used == null) continue;
                    int lastRow = used.LastRow().RowNumber(), lastCol = used.LastColumn().ColumnNumber();
                    var grid = new List<string[]>();
                    for (int r = 1; r <= lastRow; r++)
                    {
                        var row = new string[lastCol];
                        for (int c = 1; c <= lastCol; c++)
                        {
                            IXLCell cell = ws.Cell(r, c);
                            if (cell.IsMerged() && !cell.Address.Equals(cell.MergedRange().FirstCell().Address))
                            {
                                row[c - 1] = string.Empty; // une cellule fusionnee n'est lue qu'une fois
                                continue;
                            }
                            // Nombre : virgule decimale sans separateur de milliers (lu sans ambiguite par Mercuriale.TryNumber).
                            row[c - 1] = cell.DataType == XLDataType.Number
                                ? ((decimal)cell.GetDouble()).ToString("0.##########", CultureInfo.InvariantCulture).Replace('.', ',')
                                : cell.GetFormattedString();
                        }
                        grid.Add(row);
                    }
                    sheets.Add(new KeyValuePair<string, IList<string[]>>(wb.Worksheets.Count > 1 ? ws.Name : null, grid));
                }
            }
            return Mercuriale.FromSheets(sheets, name, out problem);
        }
    }
}
