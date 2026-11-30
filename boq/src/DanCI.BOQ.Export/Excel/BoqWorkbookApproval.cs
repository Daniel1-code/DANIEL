using System.Linq;
using ClosedXML.Excel;
using DanCI.BOQ.Core.Validation;

namespace DanCI.BOQ.Export.Excel
{
    /// <summary>Feuille « Circuit de validation » : etat des visas pour ce devis, equipe du projet, journal complet.</summary>
    public static partial class BoqWorkbookWriter
    {
        public const string ApprovalSheetName = "Circuit de validation";

        private static void ApprovalSheet(IXLWorksheet ws, ExportContext ctx)
        {
            ApprovalState st = ctx.ApprovalState;
            ApprovalData d = ctx.Approval;
            var blue = XLColor.FromHtml("#13294B");
            int[] widths = { 18, 22, 16, 24, 14, 16, 60 };
            for (int c = 0; c < widths.Length; c++) ws.Column(c + 1).Width = widths[c];
            ws.ShowGridLines = false;
            ws.Range(1, 1, 1, 7).Merge().Value = "CIRCUIT DE VALIDATION — " + ctx.ProjectTitle;
            ws.Cell(1, 1).Style.Font.SetFontName("Segoe UI Light").Font.SetFontSize(18).Font.SetFontColor(blue);
            ws.Row(1).Height = 30;
            ws.Range(2, 1, 2, 7).Merge().Value = st.Summary;
            ws.Cell(2, 1).Style.Font.SetBold().Font.SetFontSize(12).Font.SetFontColor(XLColor.FromHtml(st.IsApproved ? "#1E7A44" : "#8A5A00"));

            int r = 4;
            string[] head = { "Étape", "Rôle (équipe)", "État", "Détail" };
            for (int c = 0; c < head.Length; c++) ws.Cell(r, c + 1).Value = head[c];
            ws.Range(r, 1, r, 7).Style.Font.SetBold().Font.SetFontColor(XLColor.White).Fill.SetBackgroundColor(blue);
            ws.Range(r, 4, r, 7).Merge();
            r++;
            foreach (StepState s in st.Steps)
            {
                ws.Cell(r, 1).Value = ApprovalWorkflow.StepName(s.Step);
                var team = d.Team.For(s.Step);
                ws.Cell(r, 2).Value = ApprovalWorkflow.RoleName(s.Step) + (team.Count == 0 ? " (toute personne)" : " : " + string.Join(", ", team));
                ws.Cell(r, 3).Value = s.Status == StepStatus.Done ? "Visé" : s.Status == StepStatus.Stale ? "Périmé" : s.Status == StepStatus.Rejected ? "Correction demandée" : "À faire";
                ws.Cell(r, 3).Style.Fill.SetBackgroundColor(XLColor.FromHtml(s.Color)).Font.SetBold();
                ws.Range(r, 4, r, 7).Merge().Value = s.Text;
                ws.Range(r, 1, r, 7).Style.Alignment.SetWrapText().Alignment.SetVertical(XLAlignmentVerticalValues.Top);
                r++;
            }
            ws.Cell(r, 1).Value = "Quatre yeux : " + (d.Team.FourEyes ? "oui" : "non");
            ws.Cell(r, 1).Style.Font.SetItalic().Font.SetFontColor(XLColor.Gray);
            r += 2;

            ws.Cell(r, 1).Value = "JOURNAL DES VISAS (complet, du plus récent au plus ancien)";
            ws.Cell(r, 1).Style.Font.SetBold().Font.SetFontColor(blue);
            r++;
            string[] jh = { "Date", "Compte", "Étape", "Action", "Indice", "Total TTC", "Commentaire" };
            for (int c = 0; c < jh.Length; c++) ws.Cell(r, c + 1).Value = jh[c];
            ws.Range(r, 1, r, 7).Style.Font.SetBold().Fill.SetBackgroundColor(XLColor.FromHtml("#DCE5F2"));
            r++;
            foreach (ApprovalEvent e in d.Events.OrderByDescending(e => e.Date))
            {
                ws.Cell(r, 1).Value = e.Date;
                ws.Cell(r, 1).Style.NumberFormat.Format = "dd/mm/yyyy hh:mm";
                ws.Cell(r, 2).Value = e.User;
                ws.Cell(r, 3).Value = ApprovalWorkflow.StepName(e.Step);
                ws.Cell(r, 4).Value = e.Action == "correction" ? "Correction demandée" : "Visé";
                ws.Cell(r, 5).Value = e.Revision ?? "—";
                ws.Cell(r, 6).Value = e.TotalIncludingVat;
                ws.Cell(r, 6).Style.NumberFormat.Format = MoneyFormat;
                ws.Cell(r, 7).Value = e.Comment ?? string.Empty;
                ws.Cell(r, 7).Style.Alignment.SetWrapText();
                r++;
            }
            r++;
            ws.Range(r, 1, r + 1, 7).Merge().Value = "Chaque visa est lié à l'empreinte du métré et à celle des prix du devis visé : si les quantités ou les prix changent ensuite, " +
                "le visa devient « périmé » et l'étape est à refaire. Le journal n'est jamais effacé.";
            ws.Range(r, 1, r + 1, 7).Style.Font.SetItalic().Font.SetFontSize(8).Font.SetFontColor(XLColor.Gray).Alignment.SetWrapText();
            ws.PageSetup.PageOrientation = XLPageOrientation.Landscape;
            ws.PageSetup.FitToPages(1, 0);
        }
    }
}
