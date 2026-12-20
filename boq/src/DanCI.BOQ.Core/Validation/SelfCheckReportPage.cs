using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace DanCI.BOQ.Core.Validation
{
    /// <summary>
    /// Rapport de l'auto-controle : une page HTML autonome (aucun appel internet), lisible a l'ecran
    /// et imprimable en PDF depuis le navigateur. Chaque quantite attendue montre son calcul a la main.
    /// </summary>
    public static class SelfCheckReportPage
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

        public static void Write(SelfCheckReport r, string path)
        {
            File.WriteAllText(path, Build(r), new UTF8Encoding(false));
        }

        private static string H(string s) => (s ?? string.Empty).Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");

        public static string Build(SelfCheckReport r)
        {
            var sb = new StringBuilder();
            string tone = r.AllPassed ? "ok" : r.Passed == r.Total && r.Total > 0 ? "warn" : "bad";
            sb.Append(@"<!doctype html><html lang=""fr""><head><meta charset=""utf-8""><meta name=""viewport"" content=""width=device-width,initial-scale=1"">
<title>Auto-contrôle DanCI</title><style>
:root{--bg:#0A1220;--panel:#101B2E;--line:#1E2C45;--ink:#E7EEF9;--sub:#8FA3C0;--ok:#2EBD6B;--warn:#FFC21A;--bad:#F0506E;--acc:#3FD0E8}
*{box-sizing:border-box}body{margin:0;background:var(--bg);color:var(--ink);font:15px/1.5 ""Segoe UI"",system-ui,sans-serif}
main{max-width:1040px;margin:0 auto;padding:40px 24px 64px}
header{display:flex;gap:28px;align-items:flex-end;justify-content:space-between;flex-wrap:wrap;padding-bottom:28px;border-bottom:1px solid var(--line)}
h1{font-size:34px;line-height:1.1;margin:0;font-weight:600;letter-spacing:-.01em}
.meta{color:var(--sub);font-size:13px;margin-top:8px}
.score{text-align:right}.score b{display:block;font-size:52px;line-height:1;font-weight:300;font-variant-numeric:tabular-nums}
.score span{color:var(--sub);font-size:13px}
.verdict{margin:28px 0 8px;padding:18px 22px;border-left:4px solid var(--c);background:var(--panel);border-radius:0 10px 10px 0;font-size:18px}
.ok{--c:var(--ok)}.warn{--c:var(--warn)}.bad{--c:var(--bad)}
.lead{color:var(--sub);max-width:70ch;margin:14px 0 0}
section{margin-top:44px}h2{font-size:21px;font-weight:600;margin:0 0 4px}
.purpose{color:var(--sub);margin:0 0 16px;max-width:75ch}
.tw{overflow-x:auto;-webkit-overflow-scrolling:touch}table{width:100%;min-width:520px;border-collapse:collapse;font-variant-numeric:tabular-nums}
th{font-size:12px;color:var(--sub);font-weight:500;text-align:left;padding:8px 10px;border-bottom:1px solid var(--line)}
td{padding:11px 10px;border-bottom:1px solid var(--line);vertical-align:top}
td.n{text-align:right;white-space:nowrap}th.n{text-align:right}
.f{display:block;color:var(--sub);font-size:12.5px;margin-top:3px}
.pill{display:inline-block;padding:2px 10px;border-radius:99px;font-size:12px;font-weight:600;color:#08111F;background:var(--c);white-space:nowrap}
.skip{padding:16px 20px;background:var(--panel);border-radius:10px;color:var(--sub)}
ul.notes{color:var(--sub);font-size:13px;margin:10px 0 0;padding-left:18px}
footer{margin-top:56px;color:var(--sub);font-size:12.5px;border-top:1px solid var(--line);padding-top:18px}
@media print{body{background:#fff;color:#111}:root{--panel:#F3F6FA;--line:#DDE3EC;--sub:#555;--ink:#111}.pill{color:#fff}}
@media (max-width:640px){h1{font-size:26px}.score{text-align:left}td,th{padding:8px 6px}}
</style></head><body><main>");
            sb.Append("<header><div><h1>Auto-contrôle du métré</h1><div class=\"meta\">")
              .Append(H(r.Software)).Append(" · Revit ").Append(H(r.RevitVersion)).Append(" · ")
              .Append(H(r.Date.ToString("dddd d MMMM yyyy, HH:mm", Fr))).Append("</div></div>")
              .Append("<div class=\"score\"><b>").Append(r.Passed).Append("<span style=\"font-size:26px\"> / ").Append(r.Total)
              .Append("</span></b><span>quantités retrouvées</span></div></header>");
            sb.Append("<div class=\"verdict ").Append(tone).Append("\">").Append(H(r.Verdict)).Append("</div>");
            sb.Append("<p class=\"lead\">DanCI a construit lui-même des bâtiments d'essai aux dimensions connues, dans un projet Revit vierge, " +
                      "puis les a métrés comme un vrai projet. Chaque résultat est comparé au calcul fait à la main, écrit sous chaque ligne. " +
                      "Votre projet n'a pas été modifié ; le projet d'essai a été fermé sans être enregistré.</p>");

            foreach (SelfCheckBuildingResult b in r.Buildings)
            {
                sb.Append("<section><h2>").Append(H(b.Name)).Append("</h2><p class=\"purpose\">").Append(H(b.Purpose)).Append("</p>");
                if (b.NotRun != null)
                {
                    sb.Append("<div class=\"skip\">Non fait : ").Append(H(b.NotRun)).Append("</div>");
                }
                else
                {
                    sb.Append("<div class=\"tw\"><table><thead><tr><th>Contrôle</th><th class=\"n\">Attendu</th><th class=\"n\">Mesuré par DanCI</th><th class=\"n\">Écart</th><th>Résultat</th></tr></thead><tbody>");
                    foreach (SelfCheckLine l in b.Lines)
                    {
                        SelfCheckExpectation e = l.Expectation;
                        string c = l.Passed ? "ok" : l.Status == ModelSelfCheck.Missing ? "bad" : "warn";
                        sb.Append("<tr><td>").Append(H(e.Subject)).Append("<span class=\"f\">").Append(H(e.Formula)).Append("</span>")
                          .Append(l.Passed ? string.Empty : "<span class=\"f\">" + H(l.Comment) + "</span>").Append("</td>")
                          .Append("<td class=\"n\">").Append(H(ModelSelfCheck.Num(e.Expected, e.Unit))).Append("</td>")
                          .Append("<td class=\"n\">").Append(l.Measured.HasValue ? H(ModelSelfCheck.Num(l.Measured.Value, e.Unit)) : "—").Append("</td>")
                          .Append("<td class=\"n\">").Append(l.GapPct.HasValue ? H(l.GapPct.Value.ToString("+0.00;−0.00;0.00", Fr) + " %") : "—").Append("</td>")
                          .Append("<td><span class=\"pill ").Append(c).Append("\">").Append(H(l.Status)).Append("</span></td></tr>");
                    }
                    sb.Append("</tbody></table></div>");
                }
                if (b.Notes.Count > 0)
                    sb.Append("<ul class=\"notes\">").Append(string.Concat(b.Notes.Select(n => "<li>" + H(n) + "</li>"))).Append("</ul>");
                sb.Append("</section>");
            }

            if (r.Project != null)
            {
                sb.Append("<section><h2>Votre projet : ").Append(H(r.ProjectName)).Append("</h2>")
                  .Append("<p class=\"purpose\">Le projet ouvert a été analysé deux fois de suite, en lecture seule, avec les réglages de l'installation : " +
                          "les deux métrés doivent être identiques. Puis ses totaux sont recoupés avec ceux de Revit et ses ratios avec les fourchettes usuelles.</p>")
                  .Append("<div class=\"tw\"><table><thead><tr><th>Contrôle</th><th class=\"n\">Valeur</th><th>Résultat</th></tr></thead><tbody>");
                foreach (SelfCheckProjectItem p in r.Project)
                {
                    string c = p.Status == ModelSelfCheck.Ok || p.Status == ModelSelfCheck.Info ? "ok" : p.Status == ModelSelfCheck.Gap ? "bad" : "warn";
                    sb.Append("<tr><td>").Append(H(p.Subject)).Append("<span class=\"f\">").Append(H(p.Advice)).Append("</span></td>")
                      .Append("<td class=\"n\">").Append(H(p.Value)).Append("</td><td><span class=\"pill ").Append(c).Append("\">").Append(H(p.Status)).Append("</span></td></tr>");
                }
                sb.Append("</tbody></table></div></section>");
            }

            sb.Append("<footer>Tolérances : 0,5 % sur les volumes de béton, 1 % sur les surfaces de maçonnerie, 5 % sur la masse d'acier, aucune sur les nombres. " +
                      "Un écart désigne un point à examiner : envoyez ce rapport au support avec le fichier d'Autotest.</footer>");
            sb.Append("</main></body></html>");
            return sb.ToString();
        }
    }
}
