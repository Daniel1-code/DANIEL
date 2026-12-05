using System.Linq;

namespace DanCI.Studio.Common
{
    /// <summary>Texte a traduire (toutes les extensions) : cle du fichier de langue et arguments.</summary>
    public sealed class LocalText
    {
        public LocalText() { }

        public LocalText(string key, params object[] args)
        {
            Key = key;
            Args = args ?? new object[0];
        }

        public string Key { get; set; }
        public object[] Args { get; set; } = new object[0];

        /// <summary>Texte dans la langue choisie (les arguments LocalText sont traduits aussi).</summary>
        public string Render(Localizer tr)
        {
            object[] args = (Args ?? new object[0]).Select(a => a is LocalText inner ? inner.Render(tr) : a).ToArray();
            return tr.T(Key, args);
        }
    }
}
