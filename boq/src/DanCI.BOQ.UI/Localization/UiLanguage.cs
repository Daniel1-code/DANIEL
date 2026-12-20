using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
using DanCI.BOQ.Core.Localization;
using DanCI.BOQ.UI.Themes;

namespace DanCI.BOQ.UI.Localization
{
    /// <summary>
    /// 0.239.0 : interface DanCI en anglais.
    /// Les textes sont traduits AU MOMENT DE L'AFFICHAGE, element par element, dans les seules fenetres DanCI
    /// (jamais dans l'interface de Revit). Les valeurs liees aux donnees ne sont jamais renvoyees vers les donnees :
    /// une liaison a double sens (saisie) n'est pas touchee. Les calculs, les fichiers et les exports ne changent pas.
    /// </summary>
    public static class UiLanguage
    {
        private static readonly List<WeakReference<DependencyObject>> roots = new List<WeakReference<DependencyObject>>();
        private static readonly ConditionalWeakTable<DependencyObject, HashSet<DependencyProperty>> hooked = new ConditionalWeakTable<DependencyObject, HashSet<DependencyProperty>>();
        private static readonly ConditionalWeakTable<FrameworkElement, List<Action>> unhooks = new ConditionalWeakTable<FrameworkElement, List<Action>>();
        private static bool registered;
        [ThreadStatic] private static bool busy; // la fenetre de progression a son propre fil

        /// <summary>Vrai quand l'utilisateur a choisi l'anglais (Parametres du projet > Interface).</summary>
        public static bool IsEnglish
        {
            get
            {
                try { return ThemeColors.Settings.IsEnglish; }
                catch (Exception) { return false; }
            }
        }

        /// <summary>Traduit un message (boites de dialogue, textes construits en code) ; francais tel quel sinon.</summary>
        public static string T(string french)
        {
            if (!IsEnglish || string.IsNullOrEmpty(french)) return french;
            try { return UiDictionary.English.Translate(french) ?? french; }
            catch (Exception) { return french; }
        }

        /// <summary>Declare une fenetre (ou un panneau) DanCI : ses textes seront traduits a l'affichage si l'anglais est choisi.</summary>
        public static void Attach(FrameworkElement root)
        {
            if (root == null) return;
            lock (roots)
            {
                roots.RemoveAll(r => !r.TryGetTarget(out _));
                roots.Add(new WeakReference<DependencyObject>(root));
            }
            if (!registered)
            {
                registered = true;
                EventManager.RegisterClassHandler(typeof(FrameworkElement), FrameworkElement.LoadedEvent, new RoutedEventHandler(OnLoaded), true);
                EventManager.RegisterClassHandler(typeof(FrameworkElement), FrameworkElement.UnloadedEvent, new RoutedEventHandler(OnUnloaded), true);
            }
            if (IsEnglish && root.IsLoaded) TranslateTree(root);
        }

        /// <summary>Retraduit tout ce qui est deja affiche (passage au francais → anglais sans rouvrir).</summary>
        public static void TranslateTree(DependencyObject root)
        {
            if (!IsEnglish || root == null) return;
            try
            {
                var stack = new Stack<DependencyObject>();
                stack.Push(root);
                while (stack.Count > 0)
                {
                    DependencyObject d = stack.Pop();
                    if (d is FrameworkElement fe) Translate(fe);
                    int n = d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetChildrenCount(d) : 0;
                    for (int i = 0; i < n; i++) stack.Push(VisualTreeHelper.GetChild(d, i));
                }
            }
            catch (Exception)
            {
                // L'affichage ne doit jamais casser a cause d'une traduction.
            }
        }

        /// <summary>Retraduit toutes les fenetres DanCI ouvertes (chacune sur son propre fil).</summary>
        public static void TranslateAll()
        {
            if (!IsEnglish) return;
            var list = new List<DependencyObject>();
            lock (roots)
            {
                foreach (WeakReference<DependencyObject> r in roots)
                    if (r.TryGetTarget(out DependencyObject d)) list.Add(d);
            }
            foreach (DependencyObject d in list)
            {
                try
                {
                    if (d.CheckAccess()) TranslateTree(d);
                    else d.Dispatcher.BeginInvoke(new Action(() => TranslateTree(d)));
                }
                catch (Exception)
                {
                    // Fenetre en cours de fermeture : rien.
                }
            }
        }

        private static void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (busy || !IsEnglish || !(sender is FrameworkElement fe)) return;
            try
            {
                if (InDanci(fe)) Translate(fe);
            }
            catch (Exception)
            {
                // Rien : le texte reste en francais.
            }
        }

        private static void OnUnloaded(object sender, RoutedEventArgs e)
        {
            if (!(sender is FrameworkElement fe) || !unhooks.TryGetValue(fe, out List<Action> list)) return;
            foreach (Action a in list) a();
            list.Clear();
            unhooks.Remove(fe);
        }

        /// <summary>Vrai si l'element appartient a une fenetre DanCI declaree (menus deroulants et bulles compris).</summary>
        private static bool InDanci(DependencyObject d)
        {
            var targets = new List<DependencyObject>();
            lock (roots)
                foreach (WeakReference<DependencyObject> r in roots)
                    if (r.TryGetTarget(out DependencyObject t)) targets.Add(t);
            if (targets.Count == 0) return false;
            for (int guard = 0; d != null && guard < 400; guard++)
            {
                foreach (DependencyObject t in targets)
                    if (ReferenceEquals(t, d)) return true;
                DependencyObject next = null;
                if (d is FrameworkElement f && f.Parent is Popup pop) next = pop;
                else if (d is Popup p) next = p.PlacementTarget ?? p.Parent ?? p.TemplatedParent;
                else if (d is ContextMenu cm) next = cm.PlacementTarget;
                else if (d is ToolTip tt) next = tt.PlacementTarget;
                if (next == null && (d is Visual || d is System.Windows.Media.Media3D.Visual3D)) next = VisualTreeHelper.GetParent(d);
                if (next == null) next = LogicalTreeHelper.GetParent(d);
                if (next == null && d is FrameworkElement fe2) next = fe2.TemplatedParent;
                d = next;
            }
            return false;
        }

        private static void Translate(FrameworkElement fe)
        {
            bool inCell = InDataCell(fe);
            switch (fe)
            {
                case TextBlock tb:
                    if (BindingOperations.GetBindingExpressionBase(tb, TextBlock.TextProperty) != null)
                        Property(tb, TextBlock.TextProperty, !inCell, fe);
                    else
                        Inlines(tb.Inlines, !inCell, fe);
                    break;
                case HeaderedContentControl hcc:
                    Property(hcc, HeaderedContentControl.HeaderProperty, true, fe);
                    Property(hcc, ContentControl.ContentProperty, !inCell, fe);
                    break;
                case HeaderedItemsControl hic:
                    Property(hic, HeaderedItemsControl.HeaderProperty, true, fe);
                    break;
                case ContentControl cc when !(cc is DataGridCell):
                    Property(cc, ContentControl.ContentProperty, !inCell, fe);
                    break;
            }
            if (fe is DataGrid dg)
                foreach (DataGridColumn c in dg.Columns)
                    Property(c, DataGridColumn.HeaderProperty, true, fe);
            if (fe is Window w) Property(w, Window.TitleProperty, true, fe);
            if (fe.ToolTip is string) Property(fe, FrameworkElement.ToolTipProperty, true, fe);
        }

        private static void Inlines(InlineCollection inlines, bool fragments, FrameworkElement owner)
        {
            foreach (Inline i in inlines)
            {
                if (i is Run r) Property(r, Run.TextProperty, fragments, owner);
                else if (i is Span s) Inlines(s.Inlines, fragments, owner);
            }
        }

        private static bool InDataCell(DependencyObject d)
        {
            for (int k = 0; d != null && k < 12; k++)
            {
                if (d is DataGridCell) return true;
                if (d is DataGrid) return false;
                d = d is Visual ? VisualTreeHelper.GetParent(d) : null;
            }
            return false;
        }

        /// <summary>Traduit une propriete texte ; si elle est liee (sens unique), suit aussi ses changements.</summary>
        private static void Property(DependencyObject d, DependencyProperty p, bool fragments, FrameworkElement owner)
        {
            BindingExpressionBase expr = BindingOperations.GetBindingExpressionBase(d, p);
            if (expr != null)
            {
                if (!OneWay(expr, d, p)) return;
                Hook(d, p, fragments, owner);
            }
            Apply(d, p, fragments);
        }

        private static void Apply(DependencyObject d, DependencyProperty p, bool fragments)
        {
            if (!(d.GetValue(p) is string text) || text.Length == 0) return;
            string t = UiDictionary.English.Translate(text, fragments);
            if (t == null || t == text) return;
            busy = true;
            try { d.SetCurrentValue(p, t); }
            catch (Exception) { }
            finally { busy = false; }
        }

        /// <summary>Jamais une liaison de saisie : le texte traduit ne doit pas repartir vers les donnees.</summary>
        private static bool OneWay(BindingExpressionBase expr, DependencyObject d, DependencyProperty p)
        {
            BindingMode mode;
            switch (expr.ParentBindingBase)
            {
                case Binding b: mode = b.Mode; break;
                case MultiBinding mb: mode = mb.Mode; break;
                default: return false;
            }
            if (mode == BindingMode.TwoWay || mode == BindingMode.OneWayToSource) return false;
            if (mode == BindingMode.Default && p.GetMetadata(d.GetType()) is FrameworkPropertyMetadata m && m.BindsTwoWayByDefault) return false;
            return true;
        }

        private static void Hook(DependencyObject d, DependencyProperty p, bool fragments, FrameworkElement owner)
        {
            HashSet<DependencyProperty> set = hooked.GetOrCreateValue(d);
            if (!set.Add(p)) return;
            DependencyPropertyDescriptor desc = DependencyPropertyDescriptor.FromProperty(p, d.GetType());
            if (desc == null) return;
            EventHandler h = (s, e) =>
            {
                if (busy || !IsEnglish) return;
                try { Apply(d, p, fragments); }
                catch (Exception) { }
            };
            desc.AddValueChanged(d, h);
            unhooks.GetOrCreateValue(owner).Add(() =>
            {
                desc.RemoveValueChanged(d, h);
                set.Remove(p);
            });
        }
    }
}
