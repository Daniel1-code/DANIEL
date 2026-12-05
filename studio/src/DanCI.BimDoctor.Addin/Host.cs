using System.Collections.Generic;
using System.Reflection;
using DanCI.BimDoctor.Core;
using DanCI.Studio.Common;
using DanCI.Studio.RevitCommon;

namespace DanCI.BimDoctor.Addin
{
    /// <summary>Contexte de BIM Doctor : base commune du Studio et seuils de l'extension.</summary>
    internal static class Host
    {
        public static readonly ModuleHost Shared = new ModuleHost(StudioCatalog.BimDoctor, Assembly.GetExecutingAssembly());

        public static StudioLog Log => Shared.Log;

        /// <summary>Seuils de config/bim_doctor.json (valeurs par defaut si le fichier manque ou est illisible).</summary>
        public static HealthConfig Config()
        {
            var problems = new List<string>();
            HealthConfig c = HealthConfig.Load(Shared.ConfigFolder, problems);
            foreach (string p in problems) Log.Warn("Seuils : " + p);
            return c;
        }
    }
}
