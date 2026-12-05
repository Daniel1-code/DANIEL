using ClosedXML.Excel;

namespace DanCI.BOQ.Export.Excel
{
    /// <summary>
    /// « Registre des licences DanCI » (classeur de l'editeur) : licences emises, etat calcule (valide,
    /// a renouveler sous 30 jours, expiree), activations chez les clients, mode d'emploi.
    /// </summary>
    public static class LicenseRegisterWorkbook
    {
        public static void Write(string path)
        {
            var blue = XLColor.FromHtml("#13294B");
            using (var wb = new XLWorkbook())
            {
                wb.Style.Font.FontName = "Segoe UI";
                wb.Style.Font.FontSize = 10;

                // ---- Licences emises
                IXLWorksheet ws = wb.AddWorksheet("Licences émises");
                ws.Range(1, 1, 1, 16).Merge().Value = "REGISTRE DES LICENCES DanCI — Métré & BOQ";
                ws.Cell(1, 1).Style.Font.SetFontName("Segoe UI Light").Font.SetFontSize(18).Font.SetFontColor(blue);
                ws.Row(1).Height = 30;
                ws.Range(2, 1, 2, 16).Merge().Value = "Une ligne par licence créée avec DanCI-Licences.exe. Les colonnes « Jours restants » et « État » se calculent seules " +
                                                      "(rouge : expirée ; orange : à renouveler sous 30 jours). Document personnel de l'éditeur.";
                ws.Cell(2, 1).Style.Font.SetItalic().Font.SetFontColor(XLColor.Gray);
                string[] head = { "N° de licence", "Émise le", "Titulaire (entreprise)", "Contact", "Type", "Postes prévus", "Codes des postes",
                                  "Date de fin", "Jours restants", "État", "Prix", "N° de facture", "Envoyée le", "Activée le", "Postes activés", "Commentaire" };
                int[] widths = { 24, 12, 30, 26, 12, 10, 28, 12, 12, 18, 12, 14, 12, 12, 12, 36 };
                const int hr = 4;
                for (int c = 0; c < head.Length; c++)
                {
                    ws.Cell(hr, c + 1).Value = head[c];
                    ws.Column(c + 1).Width = widths[c];
                }
                ws.Range(hr, 1, hr, head.Length).Style.Font.SetBold().Font.SetFontColor(XLColor.White).Fill.SetBackgroundColor(blue).Alignment.SetWrapText();
                int first = hr + 1, last = hr + 200;
                // Exemple : votre propre licence d'editeur.
                ws.Cell(first, 1).Value = "DANCI-EDITEUR-0001";
                ws.Cell(first, 3).Value = "DanCI — Daniel AMISI RIDVAN";
                ws.Cell(first, 5).Value = "entreprise";
                ws.Cell(first, 16).Value = "Licence de l'éditeur (vos propres postes), sans limite de durée.";
                for (int r = first; r <= last; r++)
                {
                    ws.Cell(r, 9).FormulaA1 = "IF(C" + r + "=\"\",\"\",IF(H" + r + "=\"\",\"sans limite\",H" + r + "-TODAY()))";
                    ws.Cell(r, 10).FormulaA1 = "IF(C" + r + "=\"\",\"\",IF(H" + r + "=\"\",\"Valide (sans limite)\",IF(H" + r + "<TODAY(),\"Expirée\",IF(H" + r + "-TODAY()<=30,\"À renouveler\",\"Valide\"))))";
                }
                foreach (int c in new[] { 2, 8, 13, 14 }) ws.Range(first, c, last, c).Style.NumberFormat.Format = "dd/mm/yyyy";
                ws.Range(first, 11, last, 11).Style.NumberFormat.Format = "#,##0.00";
                ws.Range(first, 5, last, 5).CreateDataValidation().List("\"entreprise,poste,evaluation\"", true);
                IXLRange state = ws.Range(first, 10, last, 10);
                state.AddConditionalFormat().WhenEquals("\"Expirée\"").Fill.SetBackgroundColor(XLColor.FromHtml("#FBE1E5")).Font.SetFontColor(XLColor.FromHtml("#B4233F")).Font.SetBold();
                state.AddConditionalFormat().WhenEquals("\"À renouveler\"").Fill.SetBackgroundColor(XLColor.FromHtml("#FFF4D6")).Font.SetFontColor(XLColor.FromHtml("#8A5A00")).Font.SetBold();
                state.AddConditionalFormat().WhenStartsWith("Valide").Font.SetFontColor(XLColor.FromHtml("#1E7A44"));
                IXLTable table = ws.Range(hr, 1, last, head.Length).CreateTable("Licences");
                table.Theme = XLTableTheme.TableStyleLight9;
                ws.SheetView.FreezeRows(hr);

                // ---- Activations
                IXLWorksheet act = wb.AddWorksheet("Activations");
                act.Range(1, 1, 1, 9).Merge().Value = "ACTIVATIONS CHEZ LES CLIENTS";
                act.Cell(1, 1).Style.Font.SetFontName("Segoe UI Light").Font.SetFontSize(18).Font.SetFontColor(blue);
                act.Row(1).Height = 30;
                string[] ah = { "Date", "N° de licence", "Client", "Nom de l'ordinateur", "Code du poste", "Message affiché dans DanCI", "Installée par (client)", "Vérifiée par", "Remarque" };
                int[] aw = { 12, 24, 28, 22, 22, 40, 22, 16, 36 };
                for (int c = 0; c < ah.Length; c++)
                {
                    act.Cell(3, c + 1).Value = ah[c];
                    act.Column(c + 1).Width = aw[c];
                }
                act.Range(3, 1, 3, ah.Length).Style.Font.SetBold().Font.SetFontColor(XLColor.White).Fill.SetBackgroundColor(blue);
                act.Range(4, 1, 203, 1).Style.NumberFormat.Format = "dd/mm/yyyy";
                IXLTable at = act.Range(3, 1, 203, ah.Length).CreateTable("Activations");
                at.Theme = XLTableTheme.TableStyleLight9;
                act.SheetView.FreezeRows(3);

                // ---- Mode d'emploi
                IXLWorksheet help = wb.AddWorksheet("Mode d'emploi");
                help.Column(1).Width = 110;
                string[] lines =
                {
                    "MODE D'EMPLOI DU REGISTRE",
                    "1. Chaque licence créée avec DanCI-Licences.exe : une ligne dans « Licences émises » (le numéro DANCI-… est affiché par l'outil).",
                    "2. Type : entreprise (tous les postes), poste (codes des postes à recopier), evaluation (essai prolongé, avec date de fin).",
                    "3. Date de fin vide = licence sans limite de durée. Les colonnes Jours restants et État se calculent à l'ouverture du classeur.",
                    "4. Triez ou filtrez la colonne État (flèche ▼) pour voir les licences à renouveler ce mois-ci : préparez la nouvelle licence avant l'échéance.",
                    "5. Quand le client a installé sa licence : notez la date dans « Activée le » et détaillez chaque poste dans la feuille « Activations ».",
                    "6. Renouvellement : NOUVELLE ligne avec le nouveau numéro ; dans l'ancienne ligne, Commentaire : « remplacée par DANCI-… ».",
                    "7. Ce classeur ne contient aucune clé. La clé privée reste à l'abri (voir la fiche 1 du guide de l'éditeur)."
                };
                for (int i = 0; i < lines.Length; i++)
                {
                    help.Cell(i + 1, 1).Value = lines[i];
                    help.Cell(i + 1, 1).Style.Alignment.SetWrapText();
                }
                help.Cell(1, 1).Style.Font.SetBold().Font.SetFontSize(14).Font.SetFontColor(blue);

                ws.SetTabActive();
                wb.SaveAs(path);
            }
        }
    }
}
