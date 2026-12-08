using System.Collections.Generic;

namespace GameClock.Core;

/// <summary>단축키 탭의 안내 문구. 지정 결과가 재등록 실패 안내를 덮어쓰지 않게 합친다.</summary>
public static class HotkeyReport
{
    public static string Message(string result, IReadOnlyList<string> failed)
    {
        if (failed.Count == 0) return result;

        var warning = $"다른 프로그램이 사용 중이라 등록하지 못한 단축키: {string.Join(", ", failed)}";
        return result.Length == 0 ? warning : $"{result} {warning}";
    }
}
