using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ControllerWindows.Models;
using ControllerWindows.Networking;

namespace ControllerWindows.ViewModels
{
    public class DrillSessionManager
    {
        private TcpControllerServer _tcpServer;
        
        public DrillState CurrentState { get; private set; } = DrillState.Idle;
        public List<DrillResult> Results { get; private set; } = new();
        
        public int TotalReps { get; set; } = 10;
        public int TargetTimeMs { get; set; } = 500;
        public int MinWaitMs { get; set; } = 2000;
        public int MaxWaitMs { get; set; } = 5000;
        
        private int _currentRep = 0;
        private Random _rnd = new Random();
        private CancellationTokenSource _cts;
        
        private long _currentGoTimestamp;
        private string _expectedNodeId;

        // Callbacks for UI updates
        public event Action<DrillState> StateChanged;
        public event Action<DisplayTarget> DisplayChanged;
        public event Action<DrillResult> ResultRecorded;
        public event Action SessionFinished;

        public DrillSessionManager(TcpControllerServer tcpServer)
        {
            _tcpServer = tcpServer;
            _tcpServer.TapReceived += OnTapReceived;
        }

        public void StartSession()
        {
            if (CurrentState != DrillState.Idle && CurrentState != DrillState.Finished)
                return;
                
            Results.Clear();
            _currentRep = 0;
            _cts = new CancellationTokenSource();
            
            _ = RunSessionLoopAsync(_cts.Token);
        }

        public void StopSession()
        {
            _cts?.Cancel();
            ChangeState(DrillState.Idle);
            DisplayChanged?.Invoke(DisplayTarget.None);
        }

        private async Task RunSessionLoopAsync(CancellationToken token)
        {
            try
            {
                while (_currentRep < TotalReps && !token.IsCancellationRequested)
                {
                    _currentRep++;
                    
                    // RECOVERY / IDLE
                    ChangeState(DrillState.Recovery);
                    DisplayChanged?.Invoke(DisplayTarget.None);
                    int waitTime = _rnd.Next(MinWaitMs, MaxWaitMs);
                    await Task.Delay(waitTime, token);
                    
                    // ANTICIPATION
                    ChangeState(DrillState.Anticipation);
                    // Flash center or something similar
                    DisplayChanged?.Invoke(DisplayTarget.Center);
                    await Task.Delay(200, token); // Brief flash
                    DisplayChanged?.Invoke(DisplayTarget.None);
                    await Task.Delay(50, token); // tiny gap
                    
                    // GO
                    ChangeState(DrillState.Go);
                    bool goLeft = _rnd.Next(2) == 0;
                    // We assume Phone_Left / Phone_Right, or auto-assign later. We'll use these IDs:
                    _expectedNodeId = goLeft ? "Phone_Left" : "Phone_Right";
                    DisplayTarget displayTarget = goLeft ? DisplayTarget.Left : DisplayTarget.Right;
                    
                    _currentGoTimestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                    DisplayChanged?.Invoke(displayTarget);
                    
                    ChangeState(DrillState.Waiting);
                    
                    // The Waiting state continues until a hit occurs. Note we might add a max timeout.
                    // For now, we wait for OnTapReceived to progress the state.
                    
                    // We just wait here until state is no longer waiting, or timeout (e.g. 5 seconds)
                    int waited = 0;
                    while (CurrentState == DrillState.Waiting && !token.IsCancellationRequested)
                    {
                        await Task.Delay(50, token);
                        waited += 50;
                        if (waited > 5000) // Miss
                        {
                            RecordMiss();
                            break;
                        }
                    }
                }
                
                ChangeState(DrillState.Finished);
                DisplayChanged?.Invoke(DisplayTarget.None);
                SessionFinished?.Invoke();

                GenerateAnalytics();
            }
            catch (TaskCanceledException) { }
            catch (Exception ex)
            {
                Debug.WriteLine($"[SessionManager] Loop error: {ex.Message}");
            }
        }
        
        private void GenerateAnalytics()
        {
            if (Results.Count == 0) return;

            var validHits = Results.FindAll(r => r.ReactionTimeMs > 0 && r.HitNodeId != "MISS");
            double avg = 0;
            if (validHits.Count > 0) avg = validHits.Average(r => r.ReactionTimeMs);

            int successCount = Results.Count(r => r.IsSuccess(TargetTimeMs));

            Debug.WriteLine($"=== SESSION RESULTS ===");
            Debug.WriteLine($"Total Reps: {Results.Count}");
            Debug.WriteLine($"Avg Reaction Time: {avg:F1}ms");
            Debug.WriteLine($"Successful Hits (< {TargetTimeMs}ms): {successCount}/{Results.Count}");
            foreach(var r in Results)
            {
                Debug.WriteLine($"Rep {r.RepNumber}: {(r.IsSuccess(TargetTimeMs)?"[SUCCESS]":"[FAIL]")} {r.ReactionTimeMs}ms");
            }
            Debug.WriteLine($"=======================");
        }

        private void ChangeState(DrillState state)
        {
            CurrentState = state;
            StateChanged?.Invoke(state);
        }

        private void RecordMiss()
        {
             var result = new DrillResult
             {
                 RepNumber = _currentRep,
                 TargetNodeId = _expectedNodeId,
                 TargetDisplayTimestamp = _currentGoTimestamp,
                 HitNodeId = "MISS",
                 HitTimestamp = _currentGoTimestamp + 5000 
             };
             Results.Add(result);
             ResultRecorded?.Invoke(result);
             ChangeState(DrillState.Recovery); 
        }

        private void OnTapReceived(object sender, TapEventArgs e)
        {
            if (CurrentState == DrillState.Waiting)
            {
                // Valid tap during a Waiting cycle
                var result = new DrillResult
                {
                    RepNumber = _currentRep,
                    TargetNodeId = _expectedNodeId,
                    TargetDisplayTimestamp = _currentGoTimestamp,
                    HitNodeId = e.NodeId,
                    HitTimestamp = e.Timestamp
                };
                
                Results.Add(result);
                ResultRecorded?.Invoke(result);
                ChangeState(DrillState.Recovery); 
            }
            else if (CurrentState == DrillState.Anticipation || CurrentState == DrillState.Recovery)
            {
                // False start! But we might optionally track it or penalize it
                Debug.WriteLine($"[SessionManager] False start from {e.NodeId} at {e.Timestamp}");
            }
        }
    }
}