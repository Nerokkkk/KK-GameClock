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
    /// <param name="projectIds">생략하면 접근할 수 있는 모든 프로젝트. 받은 편지함은 "inbox".</param>
    Task<IReadOnlyList<TickTickTaskDto>> GetUndoneTasksAsync(
        DateTimeOffset from, DateTimeOffset to, IReadOnlyList<string>? projectIds = null);

    Task<IReadOnlyList<TickTickProjectDto>> GetProjectsAsync();

    /// <summary>프로젝트 하나의 미완료 할일. 받은 편지함은 "inbox".</summary>
    Task<IReadOnlyList<TickTickTaskDto>> GetProjectTasksAsync(string projectId);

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

    private sealed record ProjectData(List<TickTickTaskDto>? Tasks);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public async Task<IReadOnlyList<TickTickTaskDto>> GetUndoneTasksAsync(
        DateTimeOffset from, DateTimeOffset to, IReadOnlyList<string>? projectIds = null)
    {
        var start = Stamp(from.UtcDateTime);
        var end = Stamp(to.UtcDateTime);
        object query = projectIds is null
            ? new { StartDate = start, EndDate = end }
            : new { ProjectIds = projectIds, StartDate = start, EndDate = end };
        return Parse<List<TickTickTaskDto>>(await SendAsync(HttpMethod.Post, "task/undone", query))
            ?? new List<TickTickTaskDto>();
    }

    // 페이지 인자(offset·limit)를 주면 200개로 잘리므로 주지 않는다.
    public async Task<IReadOnlyList<TickTickProjectDto>> GetProjectsAsync()
        => Parse<List<TickTickProjectDto>>(await SendAsync(HttpMethod.Get, "project"))
            ?? new List<TickTickProjectDto>();

    public async Task<IReadOnlyList<TickTickTaskDto>> GetProjectTasksAsync(string projectId)
    {
        var body = await SendAsync(HttpMethod.Get, $"project/{Uri.EscapeDataString(projectId)}/data");
        return Parse<ProjectData>(body)?.Tasks ?? new List<TickTickTaskDto>();
    }

    private static T? Parse<T>(string body)
    {
        try
        {
            return JsonSerializer.Deserialize<T>(body, JsonOptions);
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
