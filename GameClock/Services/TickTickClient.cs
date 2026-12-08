using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Threading.Tasks;

using GameClock.Core;

namespace GameClock.Services;

/// <summary>TickTick 공개 Open API 중 쓰는 것. 테스트에서는 가짜를 쓴다. 실패는 TickTickException.</summary>
public interface ITickTickClient
{
    Task<IReadOnlyList<TickTickTaskDto>> GetUndoneTasksAsync(DateTimeOffset from, DateTimeOffset to);

    /// <summary>시작 시각이 until 이전인 미완료 할일. 한 번에 최대 200건.</summary>
    Task<IReadOnlyList<TickTickTaskDto>> GetOpenTasksStartedByAsync(DateTimeOffset until);

    /// <summary>토큰이 통하는지 읽기 요청으로 확인한다.</summary>
    Task CheckAsync();

    Task CompleteTaskAsync(string projectId, string taskId);

    /// <summary>타이밍 집중 기록. 시각은 이 PC의 시각.</summary>
    Task CreateFocusAsync(string taskId, DateTime start, DateTime end);
}

/// <summary>사용자에게 그대로 보여도 되는 문구만 담는다. 요청 헤더·응답 본문·원본 예외는 옮기지 않는다.</summary>
/// <param name="isUnsent">요청이 서버에 닿지 않은 것이 확실한지. 이때만 다시 보내도 중복이 생기지 않는다.</param>
public sealed class TickTickException(string message, bool isUnsent = false) : Exception(message)
{
    public bool IsUnsent { get; } = isUnsent;
}

/// <summary>개인 API 토큰으로 부르는 실제 클라이언트.</summary>
public sealed class TickTickClient(HttpClient http, Func<string?> token) : ITickTickClient
{
    private const string BaseAddress = "https://api.ticktick.com/open/v1/";
    private const int TimingType = 1;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    // projectIds를 생략하면 접근할 수 있는 모든 프로젝트를 찾는다.
    public Task<IReadOnlyList<TickTickTaskDto>> GetUndoneTasksAsync(DateTimeOffset from, DateTimeOffset to)
        => ReadTasksAsync("task/undone", new { StartDate = Stamp(from.UtcDateTime), EndDate = Stamp(to.UtcDateTime) });

    // filter의 endDate는 할일의 startDate와 비교한다.
    public Task<IReadOnlyList<TickTickTaskDto>> GetOpenTasksStartedByAsync(DateTimeOffset until)
        => ReadTasksAsync("task/filter", new { EndDate = Stamp(until.UtcDateTime), Status = new[] { 0 } });

    private async Task<IReadOnlyList<TickTickTaskDto>> ReadTasksAsync(string path, object query)
    {
        var body = await SendAsync(HttpMethod.Post, path, query);
        try
        {
            return JsonSerializer.Deserialize<List<TickTickTaskDto>>(body, JsonOptions)
                ?? new List<TickTickTaskDto>();
        }
        catch (JsonException)
        {
            throw new TickTickException("TickTick 응답을 해석하지 못했습니다.");
        }
    }

    public Task CheckAsync() => SendAsync(HttpMethod.Get, "project");

    public Task CompleteTaskAsync(string projectId, string taskId) => SendAsync(
        HttpMethod.Post, $"project/{Uri.EscapeDataString(projectId)}/task/{Uri.EscapeDataString(taskId)}/complete");

    public Task CreateFocusAsync(string taskId, DateTime start, DateTime end) => SendAsync(HttpMethod.Post, "focus", new
    {
        Type = TimingType,
        TaskId = taskId,
        StartTime = Stamp(start.ToUniversalTime()),
        EndTime = Stamp(end.ToUniversalTime()),
    });

    private static string Stamp(DateTime utc)
        => utc.ToString("yyyy-MM-dd'T'HH:mm:ss'+0000'", CultureInfo.InvariantCulture);

    // 연결을 맺는 단계의 실패만 해당한다. 그 뒤의 끊김은 서버가 이미 처리했을 수 있다.
    private static bool IsUnsent(Exception ex) => ex is HttpRequestException
    {
        HttpRequestError: HttpRequestError.ConnectionError or HttpRequestError.NameResolutionError
            or HttpRequestError.SecureConnectionError or HttpRequestError.ProxyTunnelError,
    };

    private async Task<string> SendAsync(HttpMethod method, string path, object? body = null)
    {
        var value = token();
        if (value is null || !TickTickTokenStore.IsValid(value))
            throw new TickTickException("설정의 TickTick 탭에서 API 토큰을 저장해 주세요.");

        using var request = new HttpRequestMessage(method, BaseAddress + path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", value);
        if (body is not null)
            request.Content = new StringContent(
                JsonSerializer.Serialize(body, JsonOptions), Encoding.UTF8, "application/json");

        try
        {
            using var response = await http.SendAsync(request);
            if (response.StatusCode == HttpStatusCode.Unauthorized)
                throw new TickTickException("토큰이 만료되었거나 잘못되었습니다.");
            if (!response.IsSuccessStatusCode)
                throw new TickTickException($"TickTick 요청이 실패했습니다(HTTP {(int)response.StatusCode}).");

            return await response.Content.ReadAsStringAsync();
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            throw new TickTickException("TickTick에 연결하지 못했습니다. 인터넷 연결을 확인해 주세요.", IsUnsent(ex));
        }
        catch (TaskCanceledException)
        {
            throw new TickTickException("TickTick 연결 시간이 초과되었습니다.");
        }
    }
}
