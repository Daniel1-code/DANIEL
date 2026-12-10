using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace DanCI.BOQ.UI.Views
{
    /// <summary>
    /// Embleme DanCI : hexagone, trois dalles empilees, anneau qui tourne, etoile qui scintille.
    /// Les animations sont coupees si Windows demande de reduire les animations.
    /// </summary>
    public partial class DanciEmblem : UserControl
    {
        public DanciEmblem()
        {
            InitializeComponent();
            Loaded += (s, e) => StartIdle();
        }

        /// <summary>
        /// Animations DanCI (0.128.0) : toujours, sauf en mode « contraste eleve » de Windows. Avant, elles
        /// etaient coupees des que Windows reduisait ses propres animations (reglage « performances » ou bureau
        /// a distance), si bien que l'ecran d'ouverture et les graphiques restaient figes chez certains.
        /// </summary>
        internal static bool AnimationsAllowed
        {
            get
            {
                try { return !SystemParameters.HighContrast && !UiLight.Active; }
                catch { return true; }
            }
        }

        private void StartIdle()
        {
            if (!AnimationsAllowed) return;
            Spin.BeginAnimation(RotateTransform.AngleProperty,
                new DoubleAnimation(0, 360, new Duration(TimeSpan.FromSeconds(6))) { RepeatBehavior = RepeatBehavior.Forever });
            var tw = new DoubleAnimation(0.35, 1, new Duration(TimeSpan.FromSeconds(1.2)))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            };
            Twinkle.BeginAnimation(ScaleTransform.ScaleXProperty, tw);
            Twinkle.BeginAnimation(ScaleTransform.ScaleYProperty, tw);
        }

        /// <summary>Les trois dalles tombent l'une apres l'autre (ecran d'ouverture).</summary>
        /// <param name="force">Vrai : joue meme si Windows reduit les animations (ecran d'ouverture, 2,6 s).</param>
        public void PlayBuild(bool force = false)
        {
            if (!force && !AnimationsAllowed) return;
            Canvas[] slabs = { Slab0, Slab1, Slab2 };
            for (int i = 0; i < slabs.Length; i++)
            {
                var t = new TranslateTransform();
                slabs[i].RenderTransform = t;
                var begin = TimeSpan.FromSeconds(0.35 + i * 0.2);
                var ease = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.6 };
                t.BeginAnimation(TranslateTransform.YProperty,
                    new DoubleAnimation(-30, 0, new Duration(TimeSpan.FromSeconds(0.7))) { BeginTime = begin, EasingFunction = ease, FillBehavior = FillBehavior.HoldEnd });
                slabs[i].Opacity = 0;
                slabs[i].BeginAnimation(OpacityProperty,
                    new DoubleAnimation(0, 1, new Duration(TimeSpan.FromSeconds(0.3))) { BeginTime = begin, FillBehavior = FillBehavior.HoldEnd });
            }
        }
    }
}
