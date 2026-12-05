using System;
using System.Collections.Generic;
using System.IO;
using DanCI.Studio.Common;

namespace DanCI.BimDoctor.Core
{
    /// <summary>
    /// Seuils d'un controle. Valeur &gt;= Fail : « à corriger » ; &gt;= Warn : « à vérifier » ; sinon « conforme ».
    /// Ce sont des propositions DanCI (pratique courante des bureaux d'etudes), PAS une norme : l'entreprise les ajuste
    /// dans config/bim_doctor.json.
    /// </summary>
    public sealed class CheckThreshold
    {
        public bool Enabled { get; set; } = true;
        /// <summary>Poids dans la note sur 100.</summary>
        public int Weight { get; set; } = 5;
        public double? Warn { get; set; }
        public double? Fail { get; set; }

        public CheckThreshold() { }

        public CheckThreshold(int weight, double? warn, double? fail)
        {
            Weight = weight;
            Warn = warn;
            Fail = fail;
        }
    }

    /// <summary>Conventions de nommage de l'entreprise (expressions regulieres). Vide = non configure (aucune convention imposee).</summary>
    public sealed class NamingRules
    {
        public string Views { get; set; }
        public string Sheets { get; set; }
        public string Levels { get; set; }

        public bool Any => !string.IsNullOrWhiteSpace(Views) || !string.IsNullOrWhiteSpace(Sheets) || !string.IsNullOrWhiteSpace(Levels);
    }

    /// <summary>Reglages de BIM Doctor (config/bim_doctor.json).</summary>
    public sealed class HealthConfig
    {
        public const string FileName = "bim_doctor.json";

        public Dictionary<string, CheckThreshold> Checks { get; set; } = new Dictionary<string, CheckThreshold>(StringComparer.OrdinalIgnoreCase);
        public NamingRules Naming { get; set; } = new NamingRules();
        /// <summary>Informations du projet attendues (name, number, client, address, status, issue_date).</summary>
        public List<string> ProjectInfoRequired { get; set; } = new List<string>();
        /// <summary>Valeurs laissees par le gabarit Revit (« Project Name »...) : comptees comme manquantes.</summary>
        public List<string> ProjectInfoPlaceholders { get; set; } = new List<string>();
        /// <summary>Note minimale pour « maquette en bonne sante » et pour « a soigner ».</summary>
        public int GoodScore { get; set; } = 85;
        public int FairScore { get; set; } = 60;

        /// <summary>Valeurs par defaut (les memes que le fichier livre).</summary>
        public static HealthConfig Default()
        {
            var c = new HealthConfig();
            c.Checks[HealthChecks.Warnings] = new CheckThreshold(15, 1, 5);
            c.Checks[HealthChecks.FileSize] = new CheckThreshold(5, 200, 400);
            c.Checks[HealthChecks.CadImports] = new CheckThreshold(10, 1, 5);
            c.Checks[HealthChecks.InPlace] = new CheckThreshold(8, 5, 20);
            c.Checks[HealthChecks.UnusedFamilies] = new CheckThreshold(5, 20, 80);
            c.Checks[HealthChecks.Purgeable] = new CheckThreshold(5, 100, 500);
            c.Checks[HealthChecks.ViewsNotOnSheets] = new CheckThreshold(6, 40, 70);
            c.Checks[HealthChecks.ViewsWithoutTemplate] = new CheckThreshold(4, 50, 80);
            c.Checks[HealthChecks.Rooms] = new CheckThreshold(8, 1, 10);
            c.Checks[HealthChecks.Links] = new CheckThreshold(8, 1, 1);
            c.Checks[HealthChecks.Pinned] = new CheckThreshold(5, 1, 10);
            c.Checks[HealthChecks.Levels] = new CheckThreshold(4, 1, 3);
            c.Checks[HealthChecks.Groups] = new CheckThreshold(3, 5, 20);
            c.Checks[HealthChecks.GenericModels] = new CheckThreshold(5, 5, 15);
            c.Checks[HealthChecks.ProjectInfo] = new CheckThreshold(4, 1, 3);
            c.Checks[HealthChecks.Worksets] = new CheckThreshold(3, 1, null);
            c.Checks[HealthChecks.Naming] = new CheckThreshold(5, 1, 20);
            c.ProjectInfoRequired.AddRange(new[] { "name", "number", "client", "address" });
            c.ProjectInfoPlaceholders.AddRange(new[] { "Project Name", "Project Number", "Owner", "Enter address here", "Project Status", "Issue Date" });
            return c;
        }

        /// <summary>Lit le fichier ; un controle absent du fichier garde sa valeur par defaut.</summary>
        public static HealthConfig Load(string configDirectory, List<string> problems = null)
        {
            HealthConfig def = Default();
            string path = configDirectory == null ? null : Path.Combine(configDirectory, FileName);
            HealthConfig read = path != null && File.Exists(path) ? StudioJson.Read<HealthConfig>(path, problems) : null;
            if (read == null) return def;
            foreach (var kv in def.Checks)
                if (!read.Checks.ContainsKey(kv.Key)) read.Checks[kv.Key] = kv.Value;
            read.Naming = read.Naming ?? new NamingRules();
            read.ProjectInfoRequired = read.ProjectInfoRequired ?? new List<string>();
            read.ProjectInfoPlaceholders = read.ProjectInfoPlaceholders ?? new List<string>();
            if (read.FairScore <= 0 || read.GoodScore <= read.FairScore)
            {
                problems?.Add(FileName + " : goodScore / fairScore incohérents, valeurs 85 / 60 utilisées.");
                read.GoodScore = 85;
                read.FairScore = 60;
            }
            return read;
        }

        public CheckThreshold For(string id) => Checks.TryGetValue(id, out CheckThreshold t) && t != null ? t : new CheckThreshold { Enabled = false };
    }
}
