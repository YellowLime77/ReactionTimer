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
        DispatcherQueue.TryEnqueue(() =>
        {
            TxtStatus.Text = state.ToString().ToUpper();
        });
    }

    private void OnDisplayChanged(DisplayTarget target)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            // Reset
            LeftTarget.Background = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 76, 86, 106)); // #4C566A
            RightTarget.Background = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 76, 86, 106));
            CenterBase.Background = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 76, 86, 106));
            TxtTimer.Text = "";

            switch (target)
            {
                case DisplayTarget.Left:
                    LeftTarget.Background = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 163, 190, 140)); // #A3BE8C (Greenish)
                    break;
                case DisplayTarget.Right:
                    RightTarget.Background = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 163, 190, 140));
                    break;
                case DisplayTarget.Center:
                    CenterBase.Background = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 235, 203, 139)); // #EBCB8B (Yellowish flash)
                    break;
            }
        });
    }

    private void OnResultRecorded(DrillResult result)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            string outcome = result.HitNodeId == "MISS" ? "MISS" : $"{result.ReactionTimeMs}ms";
            TxtTimer.Text = $"Rep {result.RepNumber}: {outcome}";
            Debug.WriteLine($"Rep {result.RepNumber} from {result.HitNodeId}: {outcome}");
        });
    }

    private void OnSessionFinished()
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            BtnStart.IsEnabled = true;
            BtnStart.Content = "START DRILL";

            var results = _sessionManager.Results;
            int total = results.Count;
            if (total == 0) return;

            var validHits = results.FindAll(r => r.ReactionTimeMs > 0 && r.HitNodeId != "MISS");
            double avg = validHits.Count > 0 ? validHits.Average(r => r.ReactionTimeMs) : 0;
            int success = results.Count(r => r.IsSuccess(_sessionManager.TargetTimeMs));

            TxtTimer.Text = $"Finished! Avg: {avg:0}ms | Success: {success}/{total}";
        });
    }

    private void BtnStart_Click(object sender, RoutedEventArgs e)
    {
        if (_sessionManager.CurrentState == DrillState.Idle || _sessionManager.CurrentState == DrillState.Finished)
        {
            if (int.TryParse(TxtReps.Text, out int reps)) _sessionManager.TotalReps = reps;
            if (int.TryParse(TxtTargetMs.Text, out int target)) _sessionManager.TargetTimeMs = target;
            
            BtnStart.IsEnabled = false;
            BtnStart.Content = "RUNNING...";
            _sessionManager.StartSession();
        }
    }
}
