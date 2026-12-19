using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace DanCI.BOQ.Tests
{
    /// <summary>
    /// 0.250.4 : l'autotest de la fenetre echouait sur « Cannot convert '&lt;null&gt;' ... to type Brush / FontFamily ».
    /// Toute couleur ou police LIEE dans la fenetre principale doit passer par un convertisseur (SafeBrush, SafeFont ou un
    /// autre) ou prevoir TargetNullValue : une valeur vide ne doit plus produire d'erreur de liaison.
    /// </summary>
    public class SafeBindingTests
    {
        private static readonly Regex BrushBinding = new Regex(
            @"\b(Background|Foreground|Fill|Stroke|BorderBrush|FontFamily)=""\{Binding((?:[^{}""]|\{[^{}""]*\})*)\}""", RegexOptions.Compiled);

        private static readonly Regex SetterBinding = new Regex(
            @"Property=""(Background|Foreground|Fill|Stroke|BorderBrush|FontFamily)""\s+Value=""\{Binding((?:[^{}""]|\{[^{}""]*\})*)\}""", RegexOptions.Compiled);

        [Theory]
        [InlineData("Views", "BoqWindow.xaml")]
        [InlineData("Chart", "ViewChartPanel.xaml")]     // 0.250.6 : panneau Diagramme (ouvert dans Revit pendant l'autotest)
        [InlineData("Studio", "Studio4DWindow.xaml")]
        public void Couleurs_et_polices_liees_de_la_fenetre_protegees_contre_le_vide(string folder, string file)
        {
            string xaml = File.ReadAllText(Path.Combine(FindRepoDirectory(Path.Combine("src", "DanCI.BOQ.UI", folder)), file));
            var bad = BrushBinding.Matches(xaml).Cast<Match>().Concat(SetterBinding.Matches(xaml).Cast<Match>())
                .Where(m => !m.Groups[2].Value.Contains("Converter") && !m.Groups[2].Value.Contains("TargetNullValue"))
                // Une couleur prise sur la couleur du texte d'un bouton n'est jamais vide.
                .Where(m => !Regex.IsMatch(m.Groups[2].Value, @"^\s*Foreground,\s*RelativeSource=\{RelativeSource AncestorType=Button\}\s*$"))
                .Select(m => m.Value).ToList();
            Assert.True(bad.Count == 0, "Liaisons sans protection : " + string.Join(" | ", bad));
        }

        [Fact]
        public void Aucun_effet_lie_aux_donnees()
        {
            // Un effet (ombre, lueur) n'a pas d'element parent : WPF ne peut pas y resoudre une liaison aux donnees.
            string xaml = File.ReadAllText(Path.Combine(FindRepoDirectory(Path.Combine("src", "DanCI.BOQ.UI", "Views")), "BoqWindow.xaml"));
            Assert.DoesNotMatch(new Regex(@"<DropShadowEffect[^>]*Color=""\{Binding"), xaml);
        }

        private static string FindRepoDirectory(string relative)
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                string candidate = Path.Combine(dir.FullName, relative);
                if (Directory.Exists(candidate)) return candidate;
                dir = dir.Parent;
            }
            throw new DirectoryNotFoundException(relative);
        }
    }
}
