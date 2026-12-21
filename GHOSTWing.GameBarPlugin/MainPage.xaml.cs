using System;
using System.IO;
using System.IO.Pipes;
using System.Text.Json;
using System.Threading.Tasks;
using Windows.UI.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Shapes;
using Microsoft.Gaming.XboxGameBar;
using Windows.UI;

namespace GHOSTWing.GameBarPlugin
{
    public sealed partial class MainPage : Page
    {
        private XboxGameBarWidget _widget;
        private bool _isRunning = false;
        private DispatcherTimer _toastTimer;
        private long _lastToastId = 0;

        public MainPage()
        {
            this.InitializeComponent();
            _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            _toastTimer.Tick += (s, args) =>
            {
                _toastTimer.Stop();
                ToastContainer.Visibility = Visibility.Collapsed;
            };
        }

        protected override async void OnNavigatedTo(Windows.UI.Xaml.Navigation.NavigationEventArgs e)
        {
            _widget = e.Parameter as XboxGameBarWidget;
            if (_widget != null)
            {
                _isRunning = true;
                _ = ConnectAndListenToGHOSTWing();

                _widget.PinnedChanged += (s, args) =>
                {
                    _ = Dispatcher.RunAsync(CoreDispatcherPriority.Normal, () =>
                    {
                        btnCenterFullscreen.Visibility = _widget.Pinned ? Visibility.Collapsed : Visibility.Visible;
                    });
                };
            }
        }

        private async Task ConnectAndListenToGHOSTWing()
        {
            while (_isRunning)
            {
                try
                {
                    using (var client = new NamedPipeClientStream(".", "GHOSTWingOverlayPipe", PipeDirection.In, PipeOptions.Asynchronous))
                    {
                        await client.ConnectAsync(1000);
                        using (var reader = new StreamReader(client))
                        {
                            while (client.IsConnected && _isRunning)
                            {
                                string line = await reader.ReadLineAsync();
                                if (!string.IsNullOrEmpty(line))
                                {
                                    ProcessPayload(line);
                                }
                            }
                        }
                    }
                }
                catch (Exception)
                {
                    await Task.Delay(1000);
                }
            }
        }

        private async void btnCenterFullscreen_Click(object sender, RoutedEventArgs e)
        {
            if (_widget == null) return;
            try
            {
                var displayInfo = Windows.Graphics.Display.DisplayInformation.GetForCurrentView();

                double w = displayInfo.ScreenWidthInRawPixels - 20;
                double h = displayInfo.ScreenHeightInRawPixels - 100;

                if (w > 0 && h > 0)
                {
                    await _widget.TryResizeWindowAsync(new Windows.Foundation.Size(w, h));
                    await _widget.CenterWindowAsync();
                }
            }
            catch { }
        }

        private async void ProcessPayload(string json)
        {
            try
            {
                var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
                var data = JsonSerializer.Deserialize<GHOSTWingPayload>(json, options);
                if (data == null) return;

                await Dispatcher.RunAsync(CoreDispatcherPriority.Normal, () =>
                {
                    try
                    {
                        if (data.UseGameBarOverlay)
                        {
                            // Stats Update
                            if (data.StatsEnabled)
                            {
                                StatsContainer.Visibility = Visibility.Visible;
                                txtVP.Text = data.VerticalPull.ToString("0.00");
                                txtHP.Text = data.HorizontalPull.ToString("0.00");
                                txtDL.Text = data.CycleDelay.ToString() + "ms";

                                // Color map: 0 White, 1 Red, 2 Green, 3 Blue, 4 Yellow, 5 Cyan, 6 Magenta
                                Color statColor = Colors.White;
                                if (data.StatsColorIndex == 1) statColor = Colors.Red;
                                if (data.StatsColorIndex == 2) statColor = Colors.Lime;
                                if (data.StatsColorIndex == 3) statColor = Colors.DodgerBlue;
                                if (data.StatsColorIndex == 4) statColor = Colors.Yellow;
                                if (data.StatsColorIndex == 5) statColor = Color.FromArgb(255, 91, 141, 239);
                                if (data.StatsColorIndex == 6) statColor = Colors.Magenta;

                                SolidColorBrush statBrush = new SolidColorBrush(statColor);
                                txtVP.Foreground = statBrush;
                                txtHP.Foreground = statBrush;
                                txtDL.Foreground = statBrush;
                                StatsContainer.BorderBrush = statBrush;
                                StatusDot.Fill = data.EngineActive
                                    ? new SolidColorBrush(Color.FromArgb(255, 91, 141, 239))
                                    : new SolidColorBrush(Color.FromArgb(255, 139, 145, 158));

                                txtVP.FontSize = data.StatsSize;
                                txtHP.FontSize = data.StatsSize;
                                txtDL.FontSize = data.StatsSize;
                                StatsContainer.Margin = new Thickness(data.StatsX, data.StatsY, 0, 0);
                            }
                            else
                            {
                                StatsContainer.Visibility = Visibility.Collapsed;
                            }

                            // Crosshair Update
                            if (data.CrosshairEnabled)
                            {
                                CrosshairCanvas.Visibility = Visibility.Visible;
                                DrawCrosshair(data);
                            }
                            else
                            {
                                CrosshairCanvas.Visibility = Visibility.Collapsed;
                            }

                            // Toast Update (only in Game Bar overlay mode)
                            if (data.ToastId != 0 && data.ToastId != _lastToastId && !string.IsNullOrEmpty(data.ToastMessage))
                            {
                                _lastToastId = data.ToastId;
                                txtToast.Text = data.ToastMessage;
                                ToastContainer.Visibility = Visibility.Visible;
                                _toastTimer.Stop();
                                _toastTimer.Start();
                            }
                        }
                        else
                        {
                            StatsContainer.Visibility = Visibility.Collapsed;
                            CrosshairCanvas.Visibility = Visibility.Collapsed;
                            ToastContainer.Visibility = Visibility.Collapsed;
                        }
                    }
                    catch (Exception ex)
                    {
                        txtToast.Text = "Error: " + ex.Message;
                        ToastContainer.Visibility = Visibility.Visible;
                    }
                });
            }
            catch { }
        }

        private void DrawCrosshair(GHOSTWingPayload data)
        {
            CrosshairCanvas.Children.Clear();

            // Main app combo order: 0 Green, 1 Red, 2 Cyan, 3 White, 4 Yellow
            Color color = Color.FromArgb(255, 74, 222, 128);
            if (data.CrosshairColorIndex == 1) color = Color.FromArgb(255, 248, 113, 113);
            if (data.CrosshairColorIndex == 2) color = Color.FromArgb(255, 34, 211, 238);
            if (data.CrosshairColorIndex == 3) color = Colors.White;
            if (data.CrosshairColorIndex == 4) color = Color.FromArgb(255, 250, 204, 21);

            SolidColorBrush brush = new SolidColorBrush(color);
            brush.Opacity = Math.Clamp(data.CrosshairOpacity / 100.0, 0.0, 1.0);
            SolidColorBrush outlineBrush = new SolidColorBrush(Colors.Black);
            outlineBrush.Opacity = brush.Opacity;

            string shape = "Cross";
            if (data.CrosshairShapeIndex == 1) shape = "Circle";
            if (data.CrosshairShapeIndex == 2) shape = "Dot";
            if (data.CrosshairShapeIndex == 3) shape = "Cross + Circle";
            if (data.CrosshairShapeIndex == 4) shape = "Cross + Dot";

            if (data.CrosshairOutline)
            {
                AddShape(shape, outlineBrush, data.CrosshairSize, data.CrosshairThickness + 2, data.CrosshairGap, false);
            }
            AddShape(shape, brush, data.CrosshairSize, data.CrosshairThickness, data.CrosshairGap, true);

            if (shape != "Dot" && (data.CrosshairDot || shape == "Cross + Dot"))
            {
                if (data.CrosshairOutline)
                {
                    Ellipse dotOutline = new Ellipse { Width = data.CrosshairThickness + 3, Height = data.CrosshairThickness + 3, Fill = outlineBrush };
                    Canvas.SetLeft(dotOutline, -(data.CrosshairThickness + 3) / 2);
                    Canvas.SetTop(dotOutline, -(data.CrosshairThickness + 3) / 2);
                    CrosshairCanvas.Children.Add(dotOutline);
                }
                Ellipse dot = new Ellipse { Width = data.CrosshairThickness + 1, Height = data.CrosshairThickness + 1, Fill = brush };
                Canvas.SetLeft(dot, -(data.CrosshairThickness + 1) / 2);
                Canvas.SetTop(dot, -(data.CrosshairThickness + 1) / 2);
                CrosshairCanvas.Children.Add(dot);
            }
        }

        private void AddShape(string shape, SolidColorBrush brush, double size, double thickness, double gap, bool isMain)
        {
            if (shape.Contains("Cross"))
            {
                AddRect(-thickness / 2, -gap - size, thickness, size, brush);
                AddRect(-thickness / 2, gap, thickness, size, brush);
                AddRect(-gap - size, -thickness / 2, size, thickness, brush);
                AddRect(gap, -thickness / 2, size, thickness, brush);
            }

            if (shape.Contains("Circle"))
            {
                Ellipse circle = new Ellipse { Width = size * 2, Height = size * 2, Stroke = brush, StrokeThickness = thickness };
                Canvas.SetLeft(circle, -size);
                Canvas.SetTop(circle, -size);
                CrosshairCanvas.Children.Add(circle);
            }

            if (shape == "Dot")
            {
                double dotSize = Math.Max(thickness + 1, 3);
                if (!isMain) dotSize += 2;
                Ellipse dot = new Ellipse { Width = dotSize, Height = dotSize, Fill = brush };
                Canvas.SetLeft(dot, -dotSize / 2);
                Canvas.SetTop(dot, -dotSize / 2);
                CrosshairCanvas.Children.Add(dot);
            }
        }

        private void AddRect(double left, double top, double width, double height, SolidColorBrush brush)
        {
            Rectangle rect = new Rectangle { Width = width, Height = height, Fill = brush };
            Canvas.SetLeft(rect, left);
            Canvas.SetTop(rect, top);
            CrosshairCanvas.Children.Add(rect);
        }
    }

    public class GHOSTWingPayload
    {
        public float VerticalPull { get; set; }
        public float HorizontalPull { get; set; }
        public int CycleDelay { get; set; }
        public bool EngineActive { get; set; }
        public bool UseGameBarOverlay { get; set; }

        public bool StatsEnabled { get; set; }
        public int StatsColorIndex { get; set; }
        public double StatsSize { get; set; }
        public int StatsX { get; set; }
        public int StatsY { get; set; }

        public bool CrosshairEnabled { get; set; }
        public int CrosshairShapeIndex { get; set; }
        public int CrosshairColorIndex { get; set; }
        public double CrosshairSize { get; set; }
        public double CrosshairThickness { get; set; }
        public double CrosshairGap { get; set; }
        public double CrosshairOpacity { get; set; }
        public bool CrosshairDot { get; set; }
        public bool CrosshairOutline { get; set; }

        public string ToastMessage { get; set; } = "";
        public long ToastId { get; set; }
    }
}
