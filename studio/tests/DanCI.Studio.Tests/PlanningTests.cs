using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ClosedXML.Excel;
using DanCI.Planning.Core;
using DanCI.Planning.Export;
using DanCI.Studio.Common;
using Xunit;

namespace DanCI.Studio.Tests
{
    /// <summary>Plannings d'essai ecrits a la main (pas des exports reels de P6 ou MS Project).</summary>
    internal static class PlanSample
    {
        public const string Xer =
            "ERMHDR\t19.12\t2026-11-02\tProject\tadmin\n" +
            "%T\tPROJECT\n" +
            "%F\tproj_id\tproj_short_name\tlast_recalc_date\n" +
            "%R\t1\tIMM-R+4\t2026-03-15 08:00\n" +
            "%T\tPROJWBS\n" +
            "%F\twbs_id\tproj_id\tparent_wbs_id\twbs_name\n" +
            "%R\t10\t1\t\tImmeuble R+4\n" +
            "%R\t11\t1\t10\tGros œuvre\n" +
            "%R\t12\t1\t11\tNiveau 1\n" +
            "%T\tTASK\n" +
            "%F\ttask_id\tproj_id\twbs_id\ttask_code\ttask_name\ttask_type\tstatus_code\tphys_complete_pct\ttarget_start_date\ttarget_end_date\tact_start_date\tact_end_date\n" +
            "%R\t1\t1\t12\tA1000\tPoteaux N1\tTT_Task\tTK_Complete\t100\t2026-02-02 08:00\t2026-02-20 17:00\t2026-02-02 08:00\t2026-02-19 17:00\n" +
            "%R\t2\t1\t12\tA1010\tDalle N1\tTT_Task\tTK_Active\t40\t2026-02-23 08:00\t2026-03-13 17:00\t2026-02-25 08:00\t\n" +
            "%R\t3\t1\t11\tA1020\tMurs N2\tTT_Task\tTK_NotStart\t0\t2026-03-16 08:00\t2026-04-03 17:00\t\t\n" +
            "%R\t4\t1\t10\tM100\tHors d'eau\tTT_FinMile\tTK_NotStart\t0\t2026-06-30 17:00\t2026-06-30 17:00\t\t\n" +
            "%R\t5\t1\t10\tLOE1\tDirection de chantier\tTT_LOE\tTK_Active\t0\t2026-02-02 08:00\t2026-07-31 17:00\t\t\n" +
            "%R\t6\t1\t10\tA1000\tDoublon\tTT_Task\tTK_NotStart\t0\t2026-02-02 08:00\t2026-02-03 17:00\t\t\n" +
            "%E\n";

        public const string Mspdi =
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" +
            "<Project xmlns=\"http://schemas.microsoft.com/project\"><Title>Ecole</Title><StatusDate>2026-03-01T17:00:00</StatusDate><Tasks>" +
            "<Task><UID>0</UID><ID>0</ID><Name>Ecole</Name><OutlineLevel>0</OutlineLevel><Summary>1</Summary></Task>" +
            "<Task><UID>1</UID><Name>Fondations</Name><WBS>1</WBS><OutlineLevel>1</OutlineLevel><Summary>1</Summary></Task>" +
            "<Task><UID>2</UID><Name>Semelles</Name><WBS>1.1</WBS><OutlineLevel>2</OutlineLevel><Start>2026-02-02T08:00:00</Start><Finish>2026-02-13T17:00:00</Finish><PercentComplete>100</PercentComplete><ActualStart>2026-02-02T08:00:00</ActualStart><ActualFinish>2026-02-12T17:00:00</ActualFinish></Task>" +
            "<Task><UID>3</UID><Name>Longrines</Name><WBS>1.2</WBS><OutlineLevel>2</OutlineLevel><Start>2026-02-16T08:00:00</Start><Finish>2026-02-27T17:00:00</Finish><PercentComplete>50</PercentComplete></Task>" +
            "<Task><UID>4</UID><Name>Fin fondations</Name><WBS>1.3</WBS><OutlineLevel>2</OutlineLevel><Milestone>1</Milestone><Start>2026-02-27T17:00:00</Start><Finish>2026-02-27T17:00:00</Finish></Task>" +
            "<Task><UID>5</UID><Name>Toiture</Name><WBS>1.2</WBS><OutlineLevel>1</OutlineLevel><Start>2026-04-01T08:00:00</Start><Finish>2026-04-30T17:00:00</Finish></Task>" +
            "<Task><UID>6</UID><IsNull>1</IsNull></Task>" +
            "</Tasks></Project>";

        public const string Csv =
            "Code;Libellé;Lot;Début;Fin;Avancement\n" +
            "T1;Terrassement;GO;02/02/2026;06/02/2026;100 %\n" +
            "T2;\"Béton; fondations\";GO;2026-02-09;2026-02-20;30\n" +
            "T3;Sans date;GO;;;\n" +
            "T4;Date fausse;GO;31/02/2026;05/03/2026;\n" +
            ";Sans code;GO;01/03/2026;02/03/2026;\n";

        public static ModelElementInfo E(string uid, string cat, string level, string phase = "Nouvelle construction", string code = null)
        {
            var e = new ModelElementInfo { UniqueId = uid, Id = uid.GetHashCode() & 0xFFFF, Category = cat, CategoryName = cat, Level = level, PhaseCreated = phase, Label = uid };
            if (code != null) e.Parameters["Code tâche"] = code;
            return e;
        }

        public static List<ModelElementInfo> Model() => new List<ModelElementInfo>
        {
            E("p1", "OST_StructuralColumns", "Niveau 1"),
            E("p2", "OST_StructuralColumns", "Niveau 1"),
            E("d1", "OST_Floors", "Niveau 1", code: "A1010"),
            E("w1", "OST_Walls", "Niveau 2"),
            E("w2", "OST_Walls", "Niveau 2", phase: "Existant"),
            E("x1", "OST_GenericModel", "Niveau 2")
        };
    }

    public class PlanImportTests
    {
        [Fact]
        public void Xer_activites_organigramme_et_date_d_avancement()
        {
            ImportResult r = PlanImporter.ReadXer(PlanSample.Xer);
            PlanSchedule s = r.Schedule;
            Assert.Equal(PlanFormat.PrimaveraXer, s.Format);
            Assert.Equal("IMM-R+4", s.ProjectName);
            Assert.Equal(new DateTime(2026, 3, 15, 8, 0, 0), s.StatusDate);
            Assert.Equal(new[] { "A1000", "A1010", "A1020", "M100" }, s.Activities.Select(a => a.Code));
            PlanActivity poteaux = s.Find("A1000");
            Assert.Equal("Gros œuvre / Niveau 1", poteaux.Wbs);
            Assert.Equal(new DateTime(2026, 2, 19, 17, 0, 0), poteaux.ActualFinish);
            Assert.Equal(100, poteaux.PercentComplete);
            Assert.Equal("Gros œuvre", s.Find("A1020").Wbs);
            Assert.Null(s.Find("M100").Wbs);
            Assert.True(s.Find("M100").IsMilestone);
            Assert.Null(s.Find("LOE1"));
            Assert.Contains(r.Problems, p => p.Key == "plan.import.duplicate");
        }

        [Fact]
        public void Xer_sans_table_task_est_signale()
        {
            ImportResult r = PlanImporter.ReadXer("ERMHDR\t19.12\n%T\tPROJECT\n%F\tproj_id\n%R\t1\n");
            Assert.Empty(r.Schedule.Activities);
            Assert.Contains(r.Problems, p => p.Key == "plan.import.xer_no_task");
        }

        [Fact]
        public void Ms_project_xml_ignore_recapitulatifs_et_garde_le_chemin()
        {
            ImportResult r;
            using (var ms = new MemoryStream(Encoding.UTF8.GetBytes(PlanSample.Mspdi))) r = PlanImporter.ReadMsProjectXml(ms);
            PlanSchedule s = r.Schedule;
            Assert.Equal("Ecole", s.ProjectName);
            Assert.Equal(new DateTime(2026, 3, 1, 17, 0, 0), s.StatusDate);
            Assert.Equal(new[] { "1.1", "1.2", "1.3", "5" }, s.Activities.Select(a => a.Code)); // WBS « 1.2 » en double : l'UID est pris
            Assert.Equal("Fondations", s.Find("1.1").Wbs);
            Assert.True(s.Find("1.3").IsMilestone);
            Assert.Equal(50, s.Find("1.2").PercentComplete);
            Assert.Null(s.Find("5").Wbs);
        }

        [Fact]
        public void Xml_qui_n_est_pas_un_projet_est_refuse()
        {
            using (var ms = new MemoryStream(Encoding.UTF8.GetBytes("<Workbook/>")))
                Assert.Contains(PlanImporter.ReadMsProjectXml(ms).Problems, p => p.Key == "plan.import.xml_not_project");
        }

        [Fact]
        public void Csv_francais_point_virgule_guillemets_et_dates()
        {
            ImportResult r = PlanImporter.ReadCsv(PlanSample.Csv);
            PlanSchedule s = r.Schedule;
            Assert.Equal(new[] { "T1", "T2", "T3", "T4" }, s.Activities.Select(a => a.Code));
            Assert.Equal(new DateTime(2026, 2, 6), s.Find("T1").Finish);
            Assert.Equal(100, s.Find("T1").PercentComplete);
            Assert.Equal("Béton; fondations", s.Find("T2").Name);
            Assert.Equal(new DateTime(2026, 2, 9), s.Find("T2").Start);
            Assert.Null(s.Find("T4").Start); // 31/02 n'existe pas : jamais devine
            Assert.Contains(r.Problems, p => p.Key == "plan.import.bad_date");
            Assert.Contains(r.Problems, p => p.Key == "plan.import.no_dates" && (string)p.Args[0] == "T3");
            Assert.Contains(r.Problems, p => p.Key == "plan.import.row_no_code");
        }

        [Fact]
        public void Csv_anglais_virgule()
        {
            ImportResult r = PlanImporter.ReadCsv("Activity ID,Activity Name,Start,Finish,% Complete\nA1,Piles,2026-05-04,2026-05-08,0\n");
            Assert.Single(r.Schedule.Activities);
            Assert.Equal(new DateTime(2026, 5, 8), r.Schedule.Activities[0].Finish);
        }

        [Fact]
        public void Csv_sans_colonnes_de_dates_est_refuse()
        {
            Assert.Contains(PlanImporter.ReadCsv("a;b\n1;2\n").Problems, p => p.Key == "plan.import.csv_columns");
        }

        [Fact]
        public void Fichier_par_extension_et_format_inconnu_refuse()
        {
            string dir = Paths.Temp();
            string xer = Path.Combine(dir, "p.xer");
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            File.WriteAllText(xer, PlanSample.Xer, Encoding.GetEncoding(1252));
            ImportResult r = PlanImporter.ReadFile(xer);
            Assert.Equal("Gros œuvre / Niveau 1", r.Schedule.Find("A1000").Wbs); // Windows-1252 relu correctement
            Assert.Equal("p.xer", r.Schedule.SourceFile);
            string mpp = Path.Combine(dir, "p.mpp");
            File.WriteAllText(mpp, "x");
            Assert.Throws<NotSupportedException>(() => PlanImporter.ReadFile(mpp));
        }

        [Fact]
        public void Fin_avant_debut_signalee()
        {
            ImportResult r = PlanImporter.ReadCsv("code;start;finish\nZ;10/03/2026;01/03/2026\n");
            Assert.Contains(r.Problems, p => p.Key == "plan.import.finish_before_start");
        }
    }

    public class PlanLinkTests
    {
        private static PlanSchedule Schedule() => PlanImporter.ReadXer(PlanSample.Xer).Schedule;

        [Fact]
        public void Regles_niveau_categorie_phase_parametre_et_manuel()
        {
            var rules = new List<LinkRule>
            {
                new LinkRule { TaskCode = "A1000", Kind = LinkKind.LevelCategory, Level = "Niveau 1", Category = "OST_StructuralColumns" },
                new LinkRule { TaskCode = "A1010", Kind = LinkKind.Parameter, ParameterName = "code tâche", ParameterValue = "a1010" },
                new LinkRule { TaskCode = "A1020", Kind = LinkKind.LevelCategory, Category = "OST_Walls" },
                new LinkRule { TaskCode = "A1020", Kind = LinkKind.Phase, Phase = "Existant" },
                new LinkRule { TaskCode = "M100", Kind = LinkKind.Manual, UniqueIds = { "w1", "supprime" } },
                new LinkRule { TaskCode = "ANCIEN", Kind = LinkKind.Manual, UniqueIds = { "x1" } },
                new LinkRule { TaskCode = "A1000", Kind = LinkKind.LevelCategory } // regle vide : ne prend rien
            };
            LinkResult r = Linker.Resolve(Schedule(), rules, PlanSample.Model());
            Assert.Equal(6, r.ElementCount);
            Assert.Equal(new[] { "p1", "p2" }, r.ElementsByTask["A1000"].Select(e => e.UniqueId));
            Assert.Equal("d1", Assert.Single(r.ElementsByTask["A1010"]).UniqueId);
            Assert.Equal(new[] { "w1", "w2" }, r.ElementsByTask["A1020"].Select(e => e.UniqueId)); // w2 : deux regles, compte une fois
            Assert.Equal(new[] { "A1020", "M100" }, r.TasksByElement["w1"]);
            Assert.Equal("w1", Assert.Single(r.MultiLinked).UniqueId);
            Assert.Equal("x1", Assert.Single(r.Unlinked).UniqueId); // la regle d'une tache disparue ne rattache plus
            Assert.Equal("ANCIEN", Assert.Single(r.OrphanRules).TaskCode);
            Assert.Equal(1, r.MissingManualElements);
            Assert.Empty(r.TasksWithoutElements);
            Assert.Equal(83.3, r.LinkedPercent);
        }

        [Fact]
        public void Taches_sans_element_hors_jalons()
        {
            LinkResult r = Linker.Resolve(Schedule(), new List<LinkRule>(), PlanSample.Model());
            Assert.Equal(new[] { "A1000", "A1010", "A1020" }, r.TasksWithoutElements.Select(a => a.Code));
            Assert.Equal(6, r.Unlinked.Count);
            Assert.Equal(0, r.LinkedPercent);
        }
    }

    public class FourDTests
    {
        private static PlanActivity A(string start, string finish, string aStart = null, string aFinish = null, double? pct = null) => new PlanActivity
        {
            Code = "X",
            Start = start == null ? (DateTime?)null : DateTime.Parse(start),
            Finish = finish == null ? (DateTime?)null : DateTime.Parse(finish),
            ActualStart = aStart == null ? (DateTime?)null : DateTime.Parse(aStart),
            ActualFinish = aFinish == null ? (DateTime?)null : DateTime.Parse(aFinish),
            PercentComplete = pct
        };

        [Theory]
        [InlineData("2026-02-01", FourDState.NotStarted)]
        [InlineData("2026-02-02", FourDState.InProgress)]
        [InlineData("2026-02-13", FourDState.Done)] // jour de fin : termine le soir
        [InlineData("2026-03-01", FourDState.Done)]
        public void Mode_prevu(string date, FourDState expected)
        {
            Assert.Equal(expected, FourDEngine.StateOf(A("2026-02-02T08:00", "2026-02-13T17:00"), DateTime.Parse(date), FourDMode.Planned));
        }

        [Fact]
        public void Mode_reel()
        {
            DateTime status = new DateTime(2026, 3, 1);
            // demarree en retard, pas finie, fin prevue passee : en retard
            Assert.Equal(FourDState.Late, FourDEngine.StateOf(A("2026-02-02", "2026-02-13", "2026-02-05"), new DateTime(2026, 2, 20), FourDMode.Actual, status));
            Assert.Equal(FourDState.InProgress, FourDEngine.StateOf(A("2026-02-02", "2026-02-13", "2026-02-05"), new DateTime(2026, 2, 10), FourDMode.Actual, status));
            Assert.Equal(FourDState.NotStarted, FourDEngine.StateOf(A("2026-02-02", "2026-02-13", "2026-02-05"), new DateTime(2026, 2, 3), FourDMode.Actual, status));
            Assert.Equal(FourDState.Done, FourDEngine.StateOf(A("2026-02-02", "2026-02-13", "2026-02-02", "2026-02-12"), new DateTime(2026, 2, 12), FourDMode.Actual, status));
            // avancement sans dates reelles
            Assert.Equal(FourDState.InProgress, FourDEngine.StateOf(A("2026-02-02", "2026-03-13", pct: 30), new DateTime(2026, 2, 20), FourDMode.Actual, status));
            Assert.Equal(FourDState.Done, FourDEngine.StateOf(A("2026-02-02", "2026-02-13", pct: 100), new DateTime(2026, 2, 20), FourDMode.Actual, status));
            // apres la date d'avancement : le reel n'est pas connu, on s'arrete a cette date (pas de retard invente)
            Assert.Equal(FourDState.InProgress, FourDEngine.StateOf(A("2026-02-02", "2026-03-13", pct: 30), new DateTime(2026, 6, 1), FourDMode.Actual, status));
            Assert.Equal(FourDState.Unknown, FourDEngine.StateOf(A(null, null), new DateTime(2026, 2, 20), FourDMode.Planned));
        }

        [Fact]
        public void Element_sur_plusieurs_taches()
        {
            Assert.Equal(FourDState.Late, FourDEngine.Combine(new[] { FourDState.Done, FourDState.Late }));
            Assert.Equal(FourDState.Done, FourDEngine.Combine(new[] { FourDState.Done, FourDState.Done, FourDState.Unknown }));
            Assert.Equal(FourDState.InProgress, FourDEngine.Combine(new[] { FourDState.Done, FourDState.NotStarted }));
            Assert.Equal(FourDState.NotStarted, FourDEngine.Combine(new[] { FourDState.NotStarted }));
            Assert.Equal(FourDState.Unknown, FourDEngine.Combine(new FourDState[0]));
        }

        [Fact]
        public void Etats_des_elements_a_une_date()
        {
            PlanSchedule s = PlanImporter.ReadXer(PlanSample.Xer).Schedule;
            var rules = new List<LinkRule>
            {
                new LinkRule { TaskCode = "A1000", Kind = LinkKind.LevelCategory, Category = "OST_StructuralColumns" },
                new LinkRule { TaskCode = "A1010", Kind = LinkKind.LevelCategory, Category = "OST_Floors" },
                new LinkRule { TaskCode = "A1020", Kind = LinkKind.LevelCategory, Category = "OST_Walls" }
            };
            LinkResult links = Linker.Resolve(s, rules, PlanSample.Model());
            var planned = FourDEngine.Count(FourDEngine.ElementStates(s, links, new DateTime(2026, 3, 1), FourDMode.Planned));
            Assert.Equal(2, planned[FourDState.Done]);
            Assert.Equal(1, planned[FourDState.InProgress]);
            Assert.Equal(2, planned[FourDState.NotStarted]);
            // reel au 20/03 (au-dela de l'avancement du 15/03) : la dalle n'est pas finie alors que sa fin prevue est passee
            var actual = FourDEngine.ElementStates(s, links, new DateTime(2026, 3, 20), FourDMode.Actual);
            Assert.Equal(FourDState.Late, actual["d1"]);
            Assert.Equal(FourDState.Done, actual["p1"]);
            Assert.Equal(FourDState.NotStarted, actual["w1"]);
        }
    }

    public class PlanningProjectTests
    {
        [Fact]
        public void Enregistre_et_relit_planning_regles_et_date()
        {
            string dir = Paths.Temp();
            string model = Path.Combine(dir, "Immeuble.rvt");
            string path = PlanningProject.PathFor(model);
            Assert.Equal(Path.Combine(dir, "Immeuble" + PlanningProject.Suffix), path);
            Assert.Null(PlanningProject.PathFor(string.Empty));
            var p = new PlanningProject();
            p.ReplaceSchedule(PlanImporter.ReadXer(PlanSample.Xer).Schedule);
            Assert.Equal(new DateTime(2026, 3, 15, 8, 0, 0), p.LastDate); // date d'avancement proposee
            p.Rules.Add(new LinkRule { TaskCode = "A1010", Kind = LinkKind.Parameter, ParameterName = "Code tâche", ParameterValue = "A1010" });
            p.Rules.Add(new LinkRule { TaskCode = "A1000", Kind = LinkKind.Manual, UniqueIds = { "p1" } });
            p.Mode = FourDMode.Actual;
            p.Save(path);
            PlanningProject q = PlanningProject.Load(path);
            Assert.Equal(4, q.Schedule.Activities.Count);
            Assert.Equal(FourDMode.Actual, q.Mode);
            Assert.Equal(new[] { "Code tâche" }, q.ParametersToRead());
            Assert.Equal("p1", q.Rules[1].UniqueIds.Single());
            Assert.Throws<InvalidOperationException>(() => p.Save(null));
        }

        [Fact]
        public void Nouveau_planning_garde_les_regles()
        {
            var p = new PlanningProject();
            p.ReplaceSchedule(PlanImporter.ReadXer(PlanSample.Xer).Schedule);
            p.Rules.Add(new LinkRule { TaskCode = "A1000", Kind = LinkKind.Manual, UniqueIds = { "p1" } });
            p.ReplaceSchedule(PlanImporter.ReadCsv(PlanSample.Csv).Schedule);
            Assert.Single(p.Rules);
            Assert.Single(Linker.Resolve(p.Schedule, p.Rules, PlanSample.Model()).OrphanRules);
        }

        [Fact]
        public void Fichier_absent_ou_illisible_donne_un_projet_vide()
        {
            string dir = Paths.Temp();
            Assert.Null(PlanningProject.Load(Path.Combine(dir, "absent.json")).Schedule);
            string bad = Path.Combine(dir, "bad.json");
            File.WriteAllText(bad, "{ pas du json");
            var problems = new List<string>();
            Assert.Null(PlanningProject.Load(bad, problems).Schedule);
            Assert.NotEmpty(problems);
        }
    }

    public class PlanningReportTests
    {
        [Theory]
        [InlineData("fr")]
        [InlineData("en")]
        public void Excel_cinq_feuilles_csv_et_textes_traduits(string lang)
        {
            Localizer tr = Localizer.Load(Paths.Languages, lang);
            ImportResult imp = PlanImporter.ReadXer(PlanSample.Xer);
            PlanSchedule s = imp.Schedule;
            var rules = new List<LinkRule>
            {
                new LinkRule { TaskCode = "A1000", Kind = LinkKind.LevelCategory, Category = "OST_StructuralColumns" },
                new LinkRule { TaskCode = "A1010", Kind = LinkKind.LevelCategory, Category = "OST_Floors" },
                new LinkRule { TaskCode = "ANCIEN", Kind = LinkKind.Phase, Phase = "Existant" }
            };
            LinkResult links = Linker.Resolve(s, rules, PlanSample.Model());
            var notes = new List<LocalText>(imp.Problems) { new LocalText("plan.check.orphans_n", 1, "ANCIEN"), new LocalText("plan.check.after_status", "15/03/2026") };
            var ctx = new ReportContext { Tr = tr, LicenseNotice = "Version d'évaluation", ToolVersion = "BIM Planning 0.3.0", CountryName = "Sénégal" };
            string dir = Paths.Temp();
            string xlsx = Path.Combine(dir, "plan.xlsx");
            PlanningWorkbook.WriteExcel(xlsx, s, links, new DateTime(2026, 3, 1), FourDMode.Planned, notes, ctx);
            using (var wb = new XLWorkbook(xlsx))
            {
                Assert.Equal(5, wb.Worksheets.Count);
                Assert.Equal(s.Activities.Count + 1, wb.Worksheet(2).LastRowUsed().RowNumber());
                Assert.Equal(links.LinkedCount + 1, wb.Worksheet(3).LastRowUsed().RowNumber());
                foreach (IXLWorksheet ws in wb.Worksheets)
                    foreach (IXLCell c in ws.CellsUsed())
                        Assert.DoesNotContain("plan.", c.GetString());
                Assert.Contains(wb.Worksheet(1).CellsUsed(), c => c.GetString() == "Version d'évaluation");
            }
            string csv = Path.Combine(dir, "plan.csv");
            PlanningWorkbook.WriteCsv(csv, links, tr);
            string[] lines = File.ReadAllLines(csv);
            Assert.Equal(links.LinkedCount + 1, lines.Length); // elements rattaches seulement
            Assert.DoesNotContain("plan.", lines[0]);
        }

        [Theory]
        [InlineData("fr")]
        [InlineData("en")]
        public void Tous_les_textes_du_code_existent(string lang)
        {
            Localizer tr = Localizer.Load(Paths.Languages, lang);
            string src = Path.Combine(Paths.StudioRoot, "src");
            var keys = Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)
                .Where(f => f.Contains("Planning"))
                .SelectMany(f => System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(f), "\"(plan\\.[a-z_]+\\.[a-z_]+)\"").Cast<System.Text.RegularExpressions.Match>())
                .Select(m => m.Groups[1].Value).Distinct().ToList();
            Assert.True(keys.Count > 80);
            foreach (string k in keys) Assert.NotEqual(k, tr.T(k));
            foreach (FourDState st in Enum.GetValues(typeof(FourDState))) Assert.DoesNotContain("plan.", PlanningWorkbook.StateLabel(st, tr));
            foreach (PlanFormat f in Enum.GetValues(typeof(PlanFormat))) Assert.NotEqual("plan.format." + f.ToString().ToLowerInvariant(), tr.T("plan.format." + f.ToString().ToLowerInvariant()));
        }
    }
}

namespace DanCI.Studio.Tests
{
    /// <summary>
    /// Revit cherche la classe de disponibilite d'un bouton dans la DLL de la commande. Une classe venant d'une autre
    /// DLL (ex. DanCI.Studio.RevitCommon) laisse le bouton grise pour toujours (erreur des versions 0.2.0 et 0.3.0).
    /// </summary>
    public class RibbonAvailabilityTests
    {
        public static IEnumerable<object[]> Addins() =>
            Directory.EnumerateDirectories(Path.Combine(Paths.StudioRoot, "src"), "*.Addin").Select(d => new object[] { Path.GetFileName(d) });

        [Theory]
        [MemberData(nameof(Addins))]
        public void Classes_de_disponibilite_declarees_dans_chaque_extension(string addin)
        {
            string dir = Path.Combine(Paths.StudioRoot, "src", addin);
            string[] files = Directory.EnumerateFiles(dir, "*.cs", SearchOption.AllDirectories)
                .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar) && !f.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar))
                .ToArray();
            string all = string.Join("\n", files.Select(File.ReadAllText));
            var used = System.Text.RegularExpressions.Regex.Matches(all, @"AvailabilityClassName\s*=\s*typeof\((\w+)\)")
                .Cast<System.Text.RegularExpressions.Match>().Select(m => m.Groups[1].Value).ToList();
            used.AddRange(System.Text.RegularExpressions.Regex.Matches(all, @"AddCommonButtons\([^;]*typeof\((\w+)\)\);")
                .Cast<System.Text.RegularExpressions.Match>().Select(m => m.Groups[1].Value));
            Assert.NotEmpty(used);
            foreach (string cls in used.Distinct())
                Assert.Matches(@"class\s+" + cls + @"\s*:", all);
        }

        [Fact]
        public void La_base_commune_ne_fournit_que_des_classes_abstraites()
        {
            string ribbon = File.ReadAllText(Path.Combine(Paths.StudioRoot, "src", "DanCI.Studio.RevitCommon", "Ribbon.cs"));
            Assert.DoesNotMatch(@"(?m)^\s*public\s+sealed\s+class\s+\w*Available\b", ribbon); // hors commentaires
            Assert.Contains("CheckAvailability(alwaysAvailable, settings)", ribbon);
        }
    }
}
