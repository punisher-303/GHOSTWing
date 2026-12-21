using System;
using System.Windows;
using System.Windows.Media;

namespace GHOSTWing
{
    public partial class StatsOverlayWindow : Window
    {
        public StatsOverlayWindow()
        {
            InitializeComponent();
        }

        public void UpdateSettings(System.Windows.Media.Color color, double size, int x, int y)
        {
            SolidColorBrush brush = new SolidColorBrush(color);
            txtVerticalPull.Foreground = brush;
            txtHorizontalPull.Foreground = brush;
            txtDelay.Foreground = brush;
            StatsContainer.BorderBrush = brush;

            txtVerticalPull.FontSize = size;
            txtHorizontalPull.FontSize = size;
            txtDelay.FontSize = size;
            lblVP.FontSize = size;
            lblHP.FontSize = size;
            lblDL.FontSize = size;

            this.Left = x;
            this.Top = y;
        }

        public void UpdateStats(double verticalPull, double horizontalPull, int delayMs, bool engineActive)
        {
            txtVerticalPull.Text = $"{verticalPull:F2}";
            txtHorizontalPull.Text = $"{horizontalPull:F2}";
            txtDelay.Text = $"{delayMs}ms";
            StatusDot.Fill = engineActive
                ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x5B, 0x8D, 0xEF))
                : new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x7D, 0x87, 0x98));
        }
    }
}
