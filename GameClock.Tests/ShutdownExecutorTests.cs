using System;
using System.Collections.Generic;
using System.ComponentModel;

using GameClock.Models;
using GameClock.Services;

using Xunit;

namespace GameClock.Tests;

// 안전: 모든 테스트는 가짜 프로세스 실행 함수를 주입한다. 실제 shutdown.exe는 절대 호출하지 않는다.
public class ShutdownExecutorTests
{
    [Theory]
    [InlineData(false, "/s /t 0")]
    [InlineData(true, "/s /t 0 /f")]
    public void 시스템_실행기는_강제_옵션에_따라_인자를_만든다(bool isForce, string expected)
    {
        var calls = new List<(string File, string Args)>();
        var executor = new SystemShutdownExecutor((file, args) => { calls.Add((file, args)); return 0; });

        Assert.True(executor.Execute(isForce));

        var call = Assert.Single(calls);
        Assert.EndsWith("shutdown.exe", call.File, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(expected, call.Args);
    }

    [Fact]
    public void 종료_코드가_0이_아니면_실패다()
        => Assert.False(new SystemShutdownExecutor((_, _) => 1).Execute(false));

    [Fact]
    public void 프로세스를_시작할_수_없으면_실패다()
        => Assert.False(new SystemShutdownExecutor((_, _) => throw new Win32Exception()).Execute(false));

    [Fact]
    public void 드라이런은_로그만_남긴다()
    {
        var logs = new List<string>();

        Assert.True(new DryRunExecutor(logs.Add).Execute(true));

        Assert.StartsWith("종료 실행됨(드라이런)", Assert.Single(logs));
    }

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(false, false, false)]
    [InlineData(false, true, true)] // 격리 실행에서는 설정과 무관하게 드라이런
    public void 드라이런_설정이나_격리_실행이면_드라이런_실행기를_고른다(bool isDryRun, bool isSandbox, bool expectsDryRun)
    {
        var system = new SystemShutdownExecutor((_, _) => 0);
        var dryRun = new DryRunExecutor(_ => { });

        var selected = ShutdownExecutors.Select(new ShutdownSettings { IsDryRun = isDryRun }, isSandbox, system, dryRun);

        Assert.Same(expectsDryRun ? dryRun : (IShutdownExecutor)system, selected);
    }
}
