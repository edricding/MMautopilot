using System;
using System.Windows.Threading;

namespace HermesLite
{
    // =====================================================================
    //  挂机引擎 —— 这里是给未来「自动挂机脚本」预留的接入层
    //  · IAutopilotTask 是脚本必须实现的接口
    //  · 现在只有一个 SimulatedGrindTask（模拟数据），用来把整条链路跑通
    // =====================================================================

    public enum EngineState { Idle, Running, Paused, Completed, Error }

    public class EngineStatus
    {
        public EngineState State = EngineState.Idle;
        public string TaskId = "";
        public string TaskName = "";
        public int Progress;
        public int Rounds;
        public int Kills;
        public TimeSpan Elapsed;
        public string Message = "";

        public string StateCode
        {
            get
            {
                switch (State)
                {
                    case EngineState.Running: return "running";
                    case EngineState.Paused: return "paused";
                    case EngineState.Completed: return "completed";
                    case EngineState.Error: return "error";
                    default: return "idle";
                }
            }
        }

        public string StateText
        {
            get
            {
                switch (State)
                {
                    case EngineState.Running: return "挂机中";
                    case EngineState.Paused: return "已暂停";
                    case EngineState.Completed: return "已完成";
                    case EngineState.Error: return "异常";
                    default: return "空闲";
                }
            }
        }
    }

    /// <summary>
    /// 自动挂机任务接口。以后接真实脚本时，实现这个接口即可，
    /// 引擎 / 远程 API / UI 都不需要改。
    /// </summary>
    public interface IAutopilotTask
    {
        string Id { get; }
        string Name { get; }
        void Start(AutopilotEngine engine);
        void Pause();
        void Resume();
        void Stop();
    }

    /// <summary>
    /// 演示任务：只产生模拟进度，不操作游戏。
    /// 真实实现里应在这里调用「检测窗口 → 识别画面 → 注入输入」的流程。
    /// </summary>
    public class SimulatedGrindTask : IAutopilotTask
    {
        public string Id { get { return "dungeon-farm"; } }
        public string Name { get { return "骷髅洞窟 · 自动狩猎"; } }
        public void Start(AutopilotEngine engine) { }
        public void Pause() { }
        public void Resume() { }
        public void Stop() { }
    }

    public class AutopilotEngine
    {
        public event Action<EngineStatus> Changed;
        public event Action<string> Logged;

        private readonly EngineStatus _st = new EngineStatus();
        private readonly DispatcherTimer _timer;
        private readonly Random _rnd = new Random(2026);
        private DateTime _startedAt;
        private IAutopilotTask _task;

        public AutopilotEngine(Dispatcher dispatcher)
        {
            _timer = new DispatcherTimer(DispatcherPriority.Background, dispatcher);
            _timer.Interval = TimeSpan.FromMilliseconds(600);
            _timer.Tick += delegate { Step(); };
        }

        public EngineStatus Status { get { return _st; } }

        public bool CanStart
        {
            get { return _st.State != EngineState.Running && _st.State != EngineState.Paused; }
        }

        public void Start(string taskId)
        {
            if (!CanStart) return;

            _task = new SimulatedGrindTask();
            _st.State = EngineState.Running;
            _st.TaskId = string.IsNullOrEmpty(taskId) ? _task.Id : taskId;
            _st.TaskName = _task.Name;
            _st.Progress = 0;
            _st.Rounds = 0;
            _st.Kills = 0;
            _st.Message = "任务已启动";
            _startedAt = DateTime.Now;
            _st.Elapsed = TimeSpan.Zero;

            _task.Start(this);
            _timer.Start();
            Emit("engine.start  task=" + _st.TaskId);
            Raise();
        }

        public void Pause()
        {
            if (_st.State != EngineState.Running) return;
            _st.State = EngineState.Paused;
            _st.Message = "已暂停";
            if (_task != null) _task.Pause();
            _timer.Stop();
            Emit("engine.pause");
            Raise();
        }

        public void Resume()
        {
            if (_st.State != EngineState.Paused) return;
            _st.State = EngineState.Running;
            _st.Message = "已恢复";
            if (_task != null) _task.Resume();
            _timer.Start();
            Emit("engine.resume");
            Raise();
        }

        public void Stop()
        {
            if (_st.State == EngineState.Idle) return;
            _timer.Stop();
            if (_task != null) { _task.Stop(); _task = null; }
            _st.State = EngineState.Completed;
            _st.Message = "任务已结束";
            Emit("engine.stop  progress=" + _st.Progress);
            Raise();
        }

        public void TogglePause()
        {
            if (_st.State == EngineState.Running) Pause();
            else if (_st.State == EngineState.Paused) Resume();
        }

        private void Step()
        {
            if (_st.State != EngineState.Running) return;

            _st.Elapsed = DateTime.Now - _startedAt;
            _st.Progress += _rnd.Next(1, 4);
            if (_st.Progress > 100) _st.Progress = 100;
            _st.Kills += _rnd.Next(4, 13);
            if (_st.Progress / 20 > _st.Rounds) _st.Rounds = _st.Progress / 20;

            if (_st.Progress >= 100)
            {
                _timer.Stop();
                _st.State = EngineState.Completed;
                _st.Message = "任务完成";
                Emit("engine.done  kills=" + _st.Kills);
            }
            Raise();
        }

        /// <summary>浠呯敤浜庢埅鍥?婕旂ず锛岀洿鎺ュ～鍏ヤ竴缁勫亣杩涘害銆?/summary>
        public void DemoSeed(int progress, int kills, int rounds)
        {
            _startedAt = DateTime.Now - TimeSpan.FromMinutes(38) - TimeSpan.FromSeconds(12);
            _st.Progress = progress;
            _st.Kills = kills;
            _st.Rounds = rounds;
            _st.Elapsed = DateTime.Now - _startedAt;
            Raise();
        }

        private void Emit(string msg) { if (Logged != null) Logged(msg); }
        private void Raise() { if (Changed != null) Changed(_st); }
    }
}
