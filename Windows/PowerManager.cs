using System;
using System.Runtime.InteropServices;

namespace CoolSleepApp
{
    /// <summary>
    /// 防止螢幕與系統因閒置而休眠。SetThreadExecutionState 的效果綁在呼叫的執行緒上，
    /// 所以只能從 UI 執行緒呼叫。
    /// </summary>
    internal sealed class PowerManager : IDisposable
    {
        [Flags]
        private enum ExecutionState : uint
        {
            SystemRequired = 0x00000001,
            DisplayRequired = 0x00000002,
            Continuous = 0x80000000,
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern ExecutionState SetThreadExecutionState(ExecutionState flags);

        public bool IsPreventingSleep { get; private set; }

        /// <summary>開啟或關閉防休眠；系統拒絕時回傳 false。</summary>
        public bool PreventSleep(bool prevent)
        {
            if (prevent == IsPreventingSleep) return true;

            var flags = prevent
                ? ExecutionState.Continuous | ExecutionState.SystemRequired | ExecutionState.DisplayRequired
                : ExecutionState.Continuous;
            if (SetThreadExecutionState(flags) == 0) return false;

            IsPreventingSleep = prevent;
            return true;
        }

        public void Dispose() => PreventSleep(false);
    }
}
