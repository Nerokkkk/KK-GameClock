using System;
using System.Diagnostics;
using System.Windows.Threading;

using GameClock.Core;
using GameClock.Views;

using Xunit;

namespace GameClock.Tests;

/// <summary>카운트다운 종료 알림창을 화면 밖에 띄우고 스스로 닫히는 시간을 잰다.</summary>
public class FinishAlertTests
{
    [Fact]
    public void 시간이_됐습니다_알림은_3초_뒤에_스스로_닫힌다()
    {
        TimeSpan? closedAfter = null;

        ChoiceWindowTests.RunSta(() =>
        {
            var window = AlertWindow.ForCountdownFinish("Ctrl+Alt+C 정지");
            var frame = new DispatcherFrame();
            var watch = new Stopwatch();
            var limit = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
            limit.Tick += (_, _) => frame.Continue = false;
            window.Closed += (_, _) =>
            {
                closedAfter = watch.Elapsed;
                frame.Continue = false;
            };

            watch.Start();
            window.ShowOn(new PxRect(-32000, -32000, 800, 600));
            limit.Start();
            Dispatcher.PushFrame(frame);
            limit.Stop();
            window.Close();
        });

        // 6초 안에 스스로 닫히지 않으면 마지막 Close()가 6초 뒤에 기록한다.
        Assert.InRange(closedAfter!.Value.TotalSeconds, 2.7, 4.5);
    }
}
