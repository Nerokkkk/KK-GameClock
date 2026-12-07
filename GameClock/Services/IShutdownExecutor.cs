namespace GameClock.Services;

/// <summary>실제 종료 동작. 테스트와 드라이런에서는 PC를 끄지 않는 구현을 쓴다.</summary>
public interface IShutdownExecutor
{
    /// <returns>종료 요청에 성공하면 true.</returns>
    bool Execute(bool isForce);
}
