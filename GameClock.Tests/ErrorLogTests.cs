using System;
using System.IO;

using GameClock.Services;

using Xunit;

namespace GameClock.Tests;

public class ErrorLogTests
{
    [Fact]
    public void 주입한_경로에_메시지와_예외를_기록한다()
    {
        var message = "테스트 메시지 " + Guid.NewGuid().ToString("N");

        ErrorLog.Write(message);
        ErrorLog.Write(new InvalidOperationException(message + " 예외"));

        // 다른 테스트가 동시에 같은 로그에 쓸 수 있으므로 공유 읽기로 연다.
        using var stream = new FileStream(TestSetup.LogPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var text = new StreamReader(stream).ReadToEnd();
        Assert.Contains(message, text);
        Assert.Contains(message + " 예외", text);
    }
}
