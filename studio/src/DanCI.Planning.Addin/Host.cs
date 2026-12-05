using System.Reflection;
using DanCI.Studio.Common;
using DanCI.Studio.RevitCommon;

namespace DanCI.Planning.Addin
{
    /// <summary>Contexte de BIM Planning : base commune du Studio.</summary>
    internal static class Host
    {
        public static readonly ModuleHost Shared = new ModuleHost(StudioCatalog.Planning, Assembly.GetExecutingAssembly());

        public static StudioLog Log => Shared.Log;
    }
}
