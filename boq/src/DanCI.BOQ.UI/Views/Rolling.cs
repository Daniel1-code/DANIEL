using System;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace DanCI.BOQ.UI.Views
{
    /// <summary>
    /// 0.189.0 — « Touche magique » du tableau de bord, affichage seulement :
    /// <list type="bullet">
    /// <item><c>Rolling.Text</c> : le nombre « roule » de l'ancienne valeur vers la nouvelle (0,7 s), puis le texte
    /// exact est pose. Le texte final est toujours celui calcule par l'analyse : rien n'est arrondi ni invente.</item>
    /// <item><c>Rolling.GrowKey</c> : la jauge se remplit de gauche a droite quand la cle change (niveau, valeur).</item>
    /// </list>
    /// Si Windows demande de reduire les animations, ou si le texte n'est pas un nombre, le texte s'affiche tel quel.
    /// Toute erreur affiche le texte exact (jamais d'arret de Revit).
    /// </summary>
    public static class Rolling
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        private static readonly Regex Number = new Regex(@"^\s*(?<n>-?\d[\d\s  ]*(?:,(?<d>\d+))?)(?<rest>.*)$", RegexOptions.Singleline | RegexOptions.CultureInvariant);
        private const double Seconds = 0.7;

        private sealed class RollState
        {
            public double Shown;
            public bool HasShown;
            public DispatcherTimer Timer;
        }

        private static readonly ConditionalWeakTable<DependencyObject, RollState> States = new ConditionalWeakTable<DependencyObject, RollState>();

        // ---- Nombres qui roulent

        public static readonly DependencyProperty TextProperty = DependencyProperty.RegisterAttached("Text", typeof(string), typeof(Rolling),
            new PropertyMetadata(null, OnTextChanged));

        public static string GetText(DependencyObject d) => (string)d.GetValue(TextProperty);
        public static void SetText(DependencyObject d, string value) => d.SetValue(TextProperty, value);

        private static void SetShown(DependencyObject d, string s)
        {
            if (d is Run r) r.Text = s ?? string.Empty;
            else if (d is TextBlock t) t.Text = s ?? string.Empty;
        }

        private static void OnTextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            string target = e.NewValue as string;
            RollState st = States.GetValue(d, _ => new RollState());
            try
            {
                st.Timer?.Stop();
                st.Timer = null;
                Match m = target == null ? null : Number.Match(target);
                if (m == null || !m.Success || !DanciEmblem.AnimationsAllowed)
                {
                    SetShown(d, target);
                    st.HasShown = false;
                    return;
                }
                string digits = m.Groups["n"].Value.Replace(" ", string.Empty).Replace(" ", string.Empty).Replace(" ", string.Empty);
                if (!double.TryParse(digits, NumberStyles.Number, Fr, out double goal))
                {
                    SetShown(d, target);
                    st.HasShown = false;
                    return;
                }
                int decimals = m.Groups["d"].Success ? m.Groups["d"].Value.Length : 0;
                bool grouped = m.Groups["n"].Value.IndexOfAny(new[] { ' ', ' ', ' ' }) >= 0 || Math.Abs(goal) >= 10000;
                string rest = m.Groups["rest"].Value;
                double from = st.HasShown ? st.Shown : 0;
                st.Shown = goal;
                st.HasShown = true;
                if (Math.Abs(from - goal) < 1e-9)
                {
                    SetShown(d, target);
                    return;
                }
                string fmt = (grouped ? "N" : "F") + decimals;
                DateTime start = DateTime.UtcNow;
                var timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(30) };
                timer.Tick += (s, a) =>
                {
                    try
                    {
                        double t = Math.Min(1, (DateTime.UtcNow - start).TotalSeconds / Seconds);
                        if (t >= 1)
                        {
                            timer.Stop();
                            SetShown(d, target);
                            return;
                        }
                        double k = 1 - Math.Pow(1 - t, 3);
                        SetShown(d, (from + (goal - from) * k).ToString(fmt, Fr) + rest);
                    }
                    catch (Exception)
                    {
                        timer.Stop();
                        SetShown(d, target);
                    }
                };
                st.Timer = timer;
                SetShown(d, from.ToString(fmt, Fr) + rest);
                timer.Start();
            }
            catch (Exception)
            {
                SetShown(d, target);
            }
        }

        // ---- Jauges qui se remplissent

        public static readonly DependencyProperty GrowKeyProperty = DependencyProperty.RegisterAttached("GrowKey", typeof(object), typeof(Rolling),
            new PropertyMetadata(null, OnGrowKeyChanged));

        public static object GetGrowKey(DependencyObject d) => d.GetValue(GrowKeyProperty);
        public static void SetGrowKey(DependencyObject d, object value) => d.SetValue(GrowKeyProperty, value);

        /// <summary>Duree du remplissage (s). 0.190.0 : la visite guidee remplit son etape en 4,5 s.</summary>
        public static readonly DependencyProperty GrowSecondsProperty = DependencyProperty.RegisterAttached("GrowSeconds", typeof(double), typeof(Rolling),
            new PropertyMetadata(0.9));

        public static double GetGrowSeconds(DependencyObject d) => (double)d.GetValue(GrowSecondsProperty);
        public static void SetGrowSeconds(DependencyObject d, double value) => d.SetValue(GrowSecondsProperty, value);

        // ---- Entree en fondu (0.190.0) : le bloc apparait en glissant un peu vers la gauche quand la cle change.

        public static readonly DependencyProperty FadeKeyProperty = DependencyProperty.RegisterAttached("FadeKey", typeof(object), typeof(Rolling),
            new PropertyMetadata(null, OnFadeKeyChanged));

        public static object GetFadeKey(DependencyObject d) => d.GetValue(FadeKeyProperty);
        public static void SetFadeKey(DependencyObject d, object value) => d.SetValue(FadeKeyProperty, value);

        private static void OnFadeKeyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (!(d is FrameworkElement fe)) return;
            try
            {
                if (!(fe.RenderTransform is TranslateTransform tt) || tt.IsFrozen)
                {
                    tt = new TranslateTransform();
                    fe.RenderTransform = tt;
                }
                if (!DanciEmblem.AnimationsAllowed)
                {
                    fe.BeginAnimation(UIElement.OpacityProperty, null);
                    tt.BeginAnimation(TranslateTransform.XProperty, null);
                    return;
                }
                var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                fe.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, new Duration(TimeSpan.FromSeconds(0.55))) { EasingFunction = ease });
                tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(14, 0, new Duration(TimeSpan.FromSeconds(0.55))) { EasingFunction = ease });
            }
            catch (Exception)
            {
                fe.BeginAnimation(UIElement.OpacityProperty, null);
            }
        }

        private static void OnGrowKeyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (!(d is FrameworkElement fe)) return;
            try
            {
                if (!(fe.RenderTransform is ScaleTransform sc) || sc.IsFrozen)
                {
                    sc = new ScaleTransform(1, 1);
                    fe.RenderTransform = sc;
                    fe.RenderTransformOrigin = new Point(0, 0.5);
                }
                if (!DanciEmblem.AnimationsAllowed)
                {
                    sc.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                    sc.ScaleX = 1;
                    return;
                }
                sc.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0, 1, new Duration(TimeSpan.FromSeconds(Math.Max(0.1, GetGrowSeconds(fe)))))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                });
            }
            catch (Exception)
            {
                fe.RenderTransform = Transform.Identity;
            }
        }

        // ---- Anneau qui tourne (0.191.0) : rotation lente et continue, arretee si Windows reduit les animations.

        public static readonly DependencyProperty SpinSecondsProperty = DependencyProperty.RegisterAttached("SpinSeconds", typeof(double), typeof(Rolling),
            new PropertyMetadata(0.0, OnSpinChanged));

        public static double GetSpinSeconds(DependencyObject d) => (double)d.GetValue(SpinSecondsProperty);
        public static void SetSpinSeconds(DependencyObject d, double value) => d.SetValue(SpinSecondsProperty, value);

        private static void OnSpinChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (!(d is FrameworkElement fe)) return;
            try
            {
                var rt = new RotateTransform();
                fe.RenderTransform = rt;
                fe.RenderTransformOrigin = new Point(0.5, 0.5);
                double sec = (double)e.NewValue;
                if (Math.Abs(sec) < 0.1 || !DanciEmblem.AnimationsAllowed) return;
                // Valeur negative : sens inverse.
                rt.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, sec > 0 ? 360 : -360, new Duration(TimeSpan.FromSeconds(Math.Abs(sec)))) { RepeatBehavior = RepeatBehavior.Forever });
            }
            catch (Exception) { }
        }
    }
}
