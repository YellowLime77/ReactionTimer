using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Foundation;
using Windows.Foundation.Collections;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using ControllerWindows.Networking;
using ControllerWindows.Models;
using ControllerWindows.ViewModels;
using System.Diagnostics;

// To learn more about WinUI...

namespace ControllerWindows;

public sealed partial class MainWindow : Window
{
    private UdpDiscoveryServer _udpServer;
    private TcpControllerServer _tcpServer;
    private DrillSessionManager _sessionManager;

    public MainWindow()
    {
        InitializeComponent();

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);

        StartNetworking();
    }

    private void StartNetworking()
    {
        _tcpServer = new TcpControllerServer();
        _tcpServer.Start();

        _sessionManager = new DrillSessionManager(_tcpServer);
        _sessionManager.StateChanged += OnStateChanged;
        _sessionManager.DisplayChanged += OnDisplayChanged;
        _sessionManager.ResultRecorded += OnResultRecorded;
        _sessionManager.SessionFinished += OnSessionFinished;

        _udpServer = new UdpDiscoveryServer();
        _udpServer.StartBroadcasting(_tcpServer.Port);
        
        _tcpServer.TapReceived += (s, e) =>
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                Debug.WriteLine($"Tap received from {e.NodeId} at {e.Timestamp}");
                // Optional UI log could go here
            });
        };
    }

    private void OnStateChanged(DrillState state)
    {
        // Status updates intentionally removed as requested
    }

    private void OnDisplayChanged(DisplayTarget target)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            if (target == DisplayTarget.None)
            {
                ActiveShapeContainer.Opacity = 0;
            }
            else if (target == DisplayTarget.Center)
            {
                ActiveShapeContainer.Opacity = 1;
                ActiveCircle.Opacity = 1;
                LeftTriangle.Opacity = 0;
                RightTriangle.Opacity = 0;

                var sb = new Microsoft.UI.Xaml.Media.Animation.Storyboard();
                
                var animW = new Microsoft.UI.Xaml.Media.Animation.DoubleAnimation() { 
                    From = 8, To = 80, 
                    Duration = new Duration(TimeSpan.FromMilliseconds(1000)),
                    EnableDependentAnimation = true
                };
                animW.EasingFunction = new Microsoft.UI.Xaml.Media.Animation.ExponentialEase() { 
                    EasingMode = Microsoft.UI.Xaml.Media.Animation.EasingMode.EaseIn 
                };
                
                var animH = new Microsoft.UI.Xaml.Media.Animation.DoubleAnimation() { 
                    From = 8, To = 80, 
                    Duration = new Duration(TimeSpan.FromMilliseconds(1000)),
                    EnableDependentAnimation = true
                };
                animH.EasingFunction = new Microsoft.UI.Xaml.Media.Animation.ExponentialEase() { 
                    EasingMode = Microsoft.UI.Xaml.Media.Animation.EasingMode.EaseIn 
                };
                
                Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTarget(animW, ActiveShapeContainer);
                Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTargetProperty(animW, "Width");
                
                Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTarget(animH, ActiveShapeContainer);
                Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTargetProperty(animH, "Height");
                
                var animTran = new Microsoft.UI.Xaml.Media.Animation.DoubleAnimation() { To = 0, Duration = new Duration(TimeSpan.Zero) };
                Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTarget(animTran, ActiveTransform);
                Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTargetProperty(animTran, "TranslateX");

                sb.Children.Add(animW);
                sb.Children.Add(animH);
                sb.Children.Add(animTran);
                sb.Begin();
            }
            else
            {
                // Left or Right (GO)
                ActiveShapeContainer.Opacity = 1;
                ActiveCircle.Opacity = 0;
                LeftTriangle.Opacity = (target == DisplayTarget.Left) ? 1 : 0;
                RightTriangle.Opacity = (target == DisplayTarget.Right) ? 1 : 0;
                
                double destinationX = (target == DisplayTarget.Left) ? -310 : 310;
                
                var sb = new Microsoft.UI.Xaml.Media.Animation.Storyboard();
                
                var animTran = new Microsoft.UI.Xaml.Media.Animation.DoubleAnimation() {
                    From = 0, To = destinationX,
                    Duration = new Duration(TimeSpan.FromMilliseconds(150))
                };
                animTran.EasingFunction = new Microsoft.UI.Xaml.Media.Animation.CubicEase() { 
                    EasingMode = Microsoft.UI.Xaml.Media.Animation.EasingMode.EaseOut 
                };
                
                Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTarget(animTran, ActiveTransform);
                Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTargetProperty(animTran, "TranslateX");
                
                // Keep size normal
                var animW = new Microsoft.UI.Xaml.Media.Animation.DoubleAnimation() { To = 80, Duration = new Duration(TimeSpan.Zero), EnableDependentAnimation = true };
                var animH = new Microsoft.UI.Xaml.Media.Animation.DoubleAnimation() { To = 80, Duration = new Duration(TimeSpan.Zero), EnableDependentAnimation = true };
                Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTarget(animW, ActiveShapeContainer);
                Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTargetProperty(animW, "Width");
                Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTarget(animH, ActiveShapeContainer);
                Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTargetProperty(animH, "Height");

                sb.Children.Add(animTran);
                sb.Children.Add(animW);
                sb.Children.Add(animH);
                sb.Begin();
            }
        });
    }

    private void OnResultRecorded(DrillResult result)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            string outcome = result.HitNodeId == "MISS" ? "MISS" : $"{result.ReactionTimeMs}ms";
            Debug.WriteLine($"Rep {result.RepNumber} from {result.HitNodeId}: {outcome}");
        });
    }

    private void OnSessionFinished()
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            BtnStart.IsEnabled = true;
            BtnStart.Content = "▶";

            var results = _sessionManager.Results;
            int total = results.Count;
            if (total == 0) return;

            var validHits = results.FindAll(r => r.ReactionTimeMs > 0 && r.HitNodeId != "MISS");
            double avg = validHits.Count > 0 ? validHits.Average(r => r.ReactionTimeMs) : 0;
            int success = results.Count(r => r.IsSuccess(_sessionManager.TargetTimeMs));
            
            TxtResultsSummary.Text = $"Finished! Avg: {avg:0}ms | Success: {success}/{total}";
            ResultsPanel.Visibility = Visibility.Visible;
            DrawGraph();
        });
    }

    private void BtnTestSync_Click(object sender, RoutedEventArgs e)
    {
        long targetTime = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + 2000; // 2 seconds from now

        var msg = new
        {
            type = "SYNC_TEST_FLASH",
            payload = new { targetTime = targetTime }
        };
        string json = System.Text.Json.JsonSerializer.Serialize(msg);
        _tcpServer.BroadcastMessage(json);

        // Flash laptop screen exactly at the target time
        long delay = targetTime - DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if (delay > 0)
        {
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(delay) };
            timer.Tick += (s, args) =>
            {
                timer.Stop();
                ActiveShapeContainer.Opacity = 1;
                ActiveCircle.Opacity = 1;
                ActiveCircle.Fill = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Yellow);
                LeftTriangle.Opacity = 0;
                RightTriangle.Opacity = 0;
                
                var revertTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
                revertTimer.Tick += (r, ea) =>
                {
                    revertTimer.Stop();
                    ActiveCircle.Fill = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.White);
                    ActiveShapeContainer.Opacity = 0;
                };
                revertTimer.Start();
            };
            timer.Start();
        }
    }

    private void GraphCanvas_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (ResultsPanel.Visibility == Visibility.Visible && _sessionManager.Results.Count > 0)
        {
            DrawGraph();
        }
    }

    private void DrawGraph()
    {
        GraphCanvas.Children.Clear();
        var results = _sessionManager.Results;
        if (results.Count == 0) return;

        double width = GraphCanvas.ActualWidth;
        double height = GraphCanvas.ActualHeight;
        
        if (width == 0 || height == 0) return;

        double targetMs = _sessionManager.TargetTimeMs;
        
        // Find max Y for scaling
        double maxTime = targetMs;
        foreach (var r in results)
        {
            if (r.HitNodeId != "MISS" && r.ReactionTimeMs > maxTime)
                maxTime = r.ReactionTimeMs;
        }
        // If a miss happened, we might just plot it at MaxTime + some padding.
        double maxGraphY = Math.Max(maxTime * 1.2, 1000); // 20% padding above highest.
        
        // Helper to convert time to Y pixel
        double TimeToY(double time)
        {
            return height - (time / maxGraphY * height);
        }

        // 1) Draw Target Line
        double targetY = TimeToY(targetMs);
        var targetLine = new Microsoft.UI.Xaml.Shapes.Line
        {
            X1 = 0,
            Y1 = targetY,
            X2 = width,
            Y2 = targetY,
            Stroke = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 163, 190, 140)), // #A3BE8C (Greenish)
            StrokeThickness = 2,
            StrokeDashArray = new Microsoft.UI.Xaml.Media.DoubleCollection { 4, 4 }
        };
        GraphCanvas.Children.Add(targetLine);

        // 2) Draw Chart Path
        var points = new Microsoft.UI.Xaml.Media.PointCollection();
        double xStep = width / (results.Count > 1 ? results.Count - 1 : 1);
        
        for (int i = 0; i < results.Count; i++)
        {
            var r = results[i];
            double x = i * xStep;
            
            // Plot Miss as top of the graph
            double y = (r.HitNodeId == "MISS" || r.ReactionTimeMs < 0) ? 0 : TimeToY(r.ReactionTimeMs);
            points.Add(new Windows.Foundation.Point(x, y));
        }

        var polyline = new Microsoft.UI.Xaml.Shapes.Polyline
        {
            Points = points,
            Stroke = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 136, 192, 208)), // #88C0D0 (Blueish)
            StrokeThickness = 3
        };
        GraphCanvas.Children.Add(polyline);

        // 3) Draw Data Vertices
        for (int i = 0; i < results.Count; i++)
        {
            var r = results[i];
            Windows.Foundation.Point pt = points[i];

            bool isSuccess = r.HitNodeId != "MISS" && r.ReactionTimeMs > 0 && r.ReactionTimeMs <= targetMs;

            var ellipse = new Microsoft.UI.Xaml.Shapes.Ellipse
            {
                Width = 10,
                Height = 10,
                Fill = new SolidColorBrush(isSuccess ? Windows.UI.Color.FromArgb(255, 163, 190, 140) : Windows.UI.Color.FromArgb(255, 191, 97, 106)), // Green or Red
                Stroke = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 46, 52, 64)),
                StrokeThickness = 2
            };

            Canvas.SetLeft(ellipse, pt.X - 5);
            Canvas.SetTop(ellipse, pt.Y - 5);

            GraphCanvas.Children.Add(ellipse);
        }
    }

    private void BtnStart_Click(object sender, RoutedEventArgs e)
    {
        if (_sessionManager.CurrentState == DrillState.Idle || _sessionManager.CurrentState == DrillState.Finished)
        {
            ResultsPanel.Visibility = Visibility.Collapsed;
            if (int.TryParse(TxtReps.Text, out int reps)) _sessionManager.TotalReps = reps;
            if (int.TryParse(TxtTargetMs.Text, out int target)) _sessionManager.TargetTimeMs = target;
            if (int.TryParse(TxtRecoveryMs.Text, out int recovery)) 
            {
                _sessionManager.MinWaitMs = recovery;
                _sessionManager.MaxWaitMs = recovery; // Lock to flat value or treat it as a max setting
            }
            
            BtnStart.IsEnabled = false;
            BtnStart.Content = "⏸";
            _sessionManager.StartSession();
        }
    }
}
