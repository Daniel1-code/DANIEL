using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Autodesk.Internal.Windows;
using Autodesk.Windows;
using DanCI.BOQ.Core.Diagnostics;
using DanCI.BOQ.Core.Model;

namespace DanCI.BOQ.Addin.Analysis
{
    /// <summary>
    /// 0.235.0 : THEME DU RUBAN DE REVIT (Reglages &gt; Interface &gt; Thème de Revit). Applique au ruban de Revit
    /// lui-meme : fond des onglets et des panneaux, ecritures, onglet actif, teinte des icones, police.
    /// Affichage seulement, rien n'est ecrit dans Revit : desactiver (ou redemarrer Revit) rend Revit d'origine.
    /// Le ruban de Revit n'est pas une API officielle (AdWindows) : chaque etape est protegee et journalisee,
    /// un echec laisse Revit tel quel.
    /// </summary>
    internal static class RevitRibbonTheme
    {
        private static Theme originalTheme;
        private static bool hooked;
        private static InterfaceSettings current;
        /// <summary>Images d'origine des boutons recolores (pour les rendre a l'identique).</summary>
        private static readonly ConditionalWeakTable<RibbonItem, OriginalImages> Originals = new ConditionalWeakTable<RibbonItem, OriginalImages>();
        private static readonly List<WeakReference<RibbonItem>> Tinted = new List<WeakReference<RibbonItem>>();
        private static readonly Dictionary<(ImageSource, string), ImageSource> TintCache = new Dictionary<(ImageSource, string), ImageSource>();

        private sealed class OriginalImages
        {
            public ImageSource Image;
            public ImageSource LargeImage;
        }

        /// <summary>Applique (ou retire) le theme choisi. A appeler sur le fil de l'interface de Revit.</summary>
        public static void Apply(InterfaceSettings s)
        {
            current = s;
            RibbonControl ribbon;
            try { ribbon = ComponentManager.Ribbon; }
            catch (Exception ex) { BoqLog.Warn("Thème de Revit : ruban inaccessible (" + ex.Message + ")."); return; }
            if (ribbon == null) return;
            Hook();
            bool on = s != null && s.RevitThemeOn;
            Step("couleurs du ruban", () => ApplyColors(on ? s : null));
            Step("police du ruban", () => ApplyFont(ribbon, on ? s : null));
            Step("icônes", () => ApplyIcons(ribbon, on ? s?.RevitIcons : null));
            BoqLog.Info(on ? "Thème de Revit appliqué (fond " + Show(s.RevitBackground) + ", écritures " + Show(s.RevitText) + ", accent " + Show(s.RevitAccent) +
                             ", icônes " + Show(s.RevitIcons) + ", police " + Show(s.RevitFont) + ")."
                           : "Thème de Revit : Revit d'origine.");
        }

        private static string Show(string v) => string.IsNullOrEmpty(v) ? "origine" : v;

        private static void Step(string what, Action a)
        {
            try { a(); }
            catch (Exception ex) { BoqLog.Warn("Thème de Revit, " + what + " non appliqué(es) : " + ex.Message); }
        }

        /// <summary>Les onglets contextuels (selection, edition…) sont crees plus tard : on les recolore a leur arrivee.</summary>
        private static void Hook()
        {
            if (hooked) return;
            hooked = true;
            ComponentManager.ItemInitialized += (sender, e) =>
            {
                try
                {
                    if (current == null || !current.RevitThemeOn || string.IsNullOrEmpty(current.RevitIcons) || e?.Item == null) return;
                    TintItem(e.Item, current.RevitIcons);
                }
                catch (Exception)
                {
                    // un bouton non recolore n'est pas une erreur
                }
            };
        }

        // ------------------------------------------------------------------ couleurs

        private static void ApplyColors(InterfaceSettings s)
        {
            if (originalTheme == null) originalTheme = ComponentManager.CurrentTheme;
            if (originalTheme == null) return;
            if (s == null || (string.IsNullOrEmpty(s.RevitBackground) && string.IsNullOrEmpty(s.RevitText) && string.IsNullOrEmpty(s.RevitAccent)))
            {
                if (!ReferenceEquals(ComponentManager.CurrentTheme, originalTheme)) ComponentManager.CurrentTheme = originalTheme;
                return;
            }
            var theme = (Theme)originalTheme.Clone();
            RibbonTheme rt = theme.Ribbon;
            if (rt == null) return;
            Brush bg = Brush(s.RevitBackground), text = Brush(s.RevitText), accent = Brush(s.RevitAccent);
            Brush bgLight = string.IsNullOrEmpty(s.RevitBackground) ? null : Brush(CustomColors.Mix(s.RevitBackground, "#FFFFFF", 0.08));
            Brush line = string.IsNullOrEmpty(s.RevitBackground) ? null : Brush(CustomColors.Mix(s.RevitBackground, "#FFFFFF", 0.22));
            Brush onAccent = string.IsNullOrEmpty(s.RevitAccent) ? null : Brush(CustomColors.GlyphFor(s.RevitAccent));
            if (bg != null)
            {
                rt.TabBarBackground = bg;
                rt.TabBarBackgroundFloating = bg;
                rt.PanelBarBackground = bg;
                rt.PanelOuterBorder = line;
                rt.TabBarBorder = line;
            }
            TabTheme tab = rt.MainTab;
            if (tab != null)
            {
                if (bg != null)
                {
                    tab.PanelBackground = bgLight;
                    tab.PanelContentBackground = bgLight;
                    tab.PanelBackgroundVerticalLeft = bgLight;
                    tab.PanelBackgroundVerticalRight = bgLight;
                    tab.PanelTitleBackground = bg;
                    tab.TabHeaderBackground = bg;
                    tab.OuterBorder = line;
                    tab.InnerBorder = line;
                    tab.PanelBorder = line;
                    tab.PanelSeparatorBrush = line;
                    tab.SlideoutPanelBorder = line;
                    tab.OverflowTabPanelBackground = bgLight;
                    tab.RolloverTabHeaderBackground = line;
                }
                if (text != null)
                {
                    tab.TabHeaderForeground = text;
                    tab.RolloverTabHeaderForeground = text;
                    tab.PanelTitleForeground = text;
                    tab.OverflowTabPanelForeground = text;
                    tab.PanelDialogBoxLauncherBrush = text;
                }
                if (accent != null)
                {
                    tab.SelectedTabHeaderBackground = accent;
                    tab.SelectedTabHeaderBorder = accent;
                    tab.SelectedTabHeaderForeground = onAccent;
                    tab.RolloverTabHeaderBorder = accent;
                    tab.PanelTitleForeground = accent;
                }
                else if (text != null)
                {
                    tab.SelectedTabHeaderForeground = text;
                }
            }
            if (text != null && rt.ItemStyle != null)
            {
                // ItemStyle n'est pas un Freezable : il est partage avec le theme d'origine. Copie avant modification.
                RibbonItemStyle copy = CopyOf(rt.ItemStyle);
                if (copy != null)
                {
                    copy.TextForeground = text;
                    copy.QatTextForeground = text;
                    rt.ItemStyle = copy;
                }
            }
            if (theme.CanFreeze) theme.Freeze();
            ComponentManager.CurrentTheme = theme;
        }

        private static RibbonItemStyle CopyOf(RibbonItemStyle source)
        {
            try
            {
                var copy = (RibbonItemStyle)Activator.CreateInstance(typeof(RibbonItemStyle), true);
                foreach (PropertyInfo p in typeof(RibbonItemStyle).GetProperties(BindingFlags.Public | BindingFlags.Instance))
                {
                    if (!p.CanRead || !p.CanWrite || p.GetIndexParameters().Length > 0) continue;
                    try { p.SetValue(copy, p.GetValue(source)); } catch (Exception) { /* propriete non copiable : valeur par defaut */ }
                }
                return copy;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static Brush Brush(string hex)
        {
            if (string.IsNullOrEmpty(hex)) return null;
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            b.Freeze();
            return b;
        }

        // ------------------------------------------------------------------ police

        private static void ApplyFont(RibbonControl ribbon, InterfaceSettings s)
        {
            if (s != null && !string.IsNullOrEmpty(s.RevitFont)) ribbon.FontFamily = new FontFamily(s.RevitFont);
            else ribbon.ClearValue(Control.FontFamilyProperty);
            if (s != null && !string.IsNullOrEmpty(s.RevitText)) ribbon.Foreground = Brush(s.RevitText);
            else ribbon.ClearValue(Control.ForegroundProperty);
        }

        // ------------------------------------------------------------------ icones

        private static void ApplyIcons(RibbonControl ribbon, string color)
        {
            // D'abord rendre les images d'origine (changement de teinte ou retour a l'origine).
            foreach (WeakReference<RibbonItem> w in Tinted)
            {
                if (!w.TryGetTarget(out RibbonItem item) || !Originals.TryGetValue(item, out OriginalImages o)) continue;
                try
                {
                    item.Image = o.Image;
                    item.LargeImage = o.LargeImage;
                }
                catch (Exception) { /* bouton disparu */ }
            }
            Tinted.Clear();
            if (string.IsNullOrEmpty(color)) return;
            int n = 0;
            foreach (RibbonTab tab in ribbon.Tabs)
            {
                // L'onglet DanCI garde ses propres couleurs (Reglages > Interface > Couleurs des icones).
                if (tab == null || string.Equals(tab.Title, BoqApplication.TabName, StringComparison.Ordinal)) continue;
                foreach (Autodesk.Windows.RibbonPanel panel in tab.Panels)
                {
                    if (panel?.Source?.Items == null) continue;
                    foreach (RibbonItem item in panel.Source.Items) n += TintTree(item, color);
                }
            }
            BoqLog.Info("Thème de Revit : " + n + " icône(s) teintée(s) en " + color + ".");
        }

        private static int TintTree(RibbonItem item, string color)
        {
            if (item == null) return 0;
            int n = TintItem(item, color) ? 1 : 0;
            if (item is RibbonRowPanel row && row.Items != null) foreach (RibbonItem c in row.Items) n += TintTree(c, color);
            if (item is RibbonListButton list && list.Items != null) foreach (RibbonItem c in list.Items) n += TintTree(c, color);
            return n;
        }

        private static bool TintItem(RibbonItem item, string color)
        {
            if (item.Image == null && item.LargeImage == null) return false;
            if (IsDanci(item)) return false;
            if (!Originals.TryGetValue(item, out OriginalImages o))
            {
                o = new OriginalImages { Image = item.Image, LargeImage = item.LargeImage };
                Originals.Add(item, o);
            }
            ImageSource small = Tint(o.Image, color), large = Tint(o.LargeImage, color);
            if (small != null) item.Image = small;
            if (large != null) item.LargeImage = large;
            Tinted.Add(new WeakReference<RibbonItem>(item));
            return true;
        }

        private static bool IsDanci(RibbonItem item) =>
            (item.Id ?? string.Empty).IndexOf("DanCI_BOQ", StringComparison.Ordinal) >= 0 ||
            (item.Name ?? string.Empty).IndexOf("DanCI_BOQ", StringComparison.Ordinal) >= 0;

        /// <summary>Meme dessin, une seule couleur : la forme (transparence) de l'icone d'origine, remplie de la teinte.</summary>
        private static ImageSource Tint(ImageSource source, string color)
        {
            if (source == null) return null;
            if (TintCache.TryGetValue((source, color), out ImageSource cached)) return cached;
            double w = source.Width, h = source.Height;
            if (w <= 0 || h <= 0 || double.IsNaN(w) || double.IsNaN(h)) return null;
            int pw = source is BitmapSource bs ? bs.PixelWidth : (int)Math.Ceiling(w);
            int ph = source is BitmapSource bs2 ? bs2.PixelHeight : (int)Math.Ceiling(h);
            var visual = new DrawingVisual();
            using (DrawingContext dc = visual.RenderOpen())
            {
                dc.PushOpacityMask(new ImageBrush(source));
                dc.DrawRectangle(Brush(color), null, new Rect(0, 0, w, h));
                dc.Pop();
            }
            var bmp = new RenderTargetBitmap(Math.Max(1, pw), Math.Max(1, ph), 96.0 * pw / w, 96.0 * ph / h, PixelFormats.Pbgra32);
            bmp.Render(visual);
            bmp.Freeze();
            TintCache[(source, color)] = bmp;
            return bmp;
        }
    }
}
