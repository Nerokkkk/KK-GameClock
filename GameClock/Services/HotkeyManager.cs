using System;
using System.Collections.Generic;
using System.Linq;

using GameClock.Core;
using GameClock.Models;

namespace GameClock.Services;

/// <summary>전역 단축키 등록기. 테스트에서는 가짜를 쓴다.</summary>
public interface IHotkeyRegistrar
{
    /// <returns>다른 프로그램이 이미 쓰는 조합이면 false.</returns>
    bool Register(int id, HotkeyGesture gesture);

    void Unregister(int id);

    event Action<int>? Pressed;
}

public enum HotkeyAssignResult { Ok, NoModifier, Duplicate, InUse }

/// <summary>
/// 항목별 단축키의 등록과 교체를 맡는다.
/// 원칙: 새 키를 먼저 등록해 보고 성공할 때만 이전 키를 놓아, 단축키가 사라지지 않게 한다.
/// </summary>
public sealed class HotkeyManager : IDisposable
{
    private const int BaseId = 0x6B00;

    // 항목마다 id를 2개 두고 번갈아 쓴다 (이전 키를 쥔 채 새 키를 등록하기 위해).
    private sealed record Binding(bool IsWanted = false, int? RegisteredId = null);

    private readonly IHotkeyRegistrar _registrar;
    private readonly Func<HotkeySettings> _settings;
    private readonly Action<HotkeySettings> _save;
    private readonly Dictionary<HotkeyAction, Binding> _bindings =
        Enum.GetValues<HotkeyAction>().ToDictionary(a => a, _ => new Binding());
    private bool _isSuspended;

    public HotkeyManager(IHotkeyRegistrar registrar, Func<HotkeySettings> settings, Action<HotkeySettings> save)
    {
        _registrar = registrar;
        _settings = settings;
        _save = save;
        _registrar.Pressed += OnPressed;
    }

    public event Action<HotkeyAction>? Pressed;

    /// <summary>지정된 키가 바뀌었다 (트레이 메뉴 문구 갱신용).</summary>
    public event Action? Changed;

    public HotkeyGesture GestureOf(HotkeyAction action) => HotkeyMap.GestureOf(_settings(), action);

    /// <returns>등록에 실패하면 false.</returns>
    public bool SetWanted(HotkeyAction action, bool isWanted)
    {
        _bindings[action] = _bindings[action] with { IsWanted = isWanted };
        if (isWanted) return _isSuspended || TryRegister(action);

        Release(action);
        return true;
    }

    public HotkeyAssignResult Assign(HotkeyAction action, HotkeyGesture gesture)
    {
        if (!gesture.IsValid) return HotkeyAssignResult.NoModifier;
        if (_bindings.Keys.Any(other => other != action && GestureOf(other) == gesture)) return HotkeyAssignResult.Duplicate;

        var binding = _bindings[action];
        if (gesture == GestureOf(action) && binding.RegisteredId is not null) return HotkeyAssignResult.Ok;

        var newId = IdOf(action, 0) == binding.RegisteredId ? IdOf(action, 1) : IdOf(action, 0);
        if (!_registrar.Register(newId, gesture)) return HotkeyAssignResult.InUse;

        Release(action);
        var isKept = _bindings[action].IsWanted && !_isSuspended;
        if (isKept) _bindings[action] = _bindings[action] with { RegisteredId = newId };
        else _registrar.Unregister(newId); // 지금은 쓰지 않는 키: 점유 여부만 확인했다.

        _save(HotkeyMap.With(_settings(), action, gesture.ToString()));
        Changed?.Invoke();
        return HotkeyAssignResult.Ok;
    }

    public HotkeyAssignResult Reset(HotkeyAction action) => Assign(action, HotkeyMap.Default(action));

    /// <summary>키 입력을 받는 동안 전부 놓는다. 그래야 이미 등록한 조합도 입력창으로 들어온다.</summary>
    public void Suspend()
    {
        _isSuspended = true;
        foreach (var action in Enum.GetValues<HotkeyAction>()) Release(action);
    }

    /// <returns>다시 등록하지 못한 항목.</returns>
    public IReadOnlyList<HotkeyAction> Resume()
    {
        _isSuspended = false;
        return Enum.GetValues<HotkeyAction>().Where(a => _bindings[a].IsWanted && !TryRegister(a)).ToList();
    }

    public void Dispose()
    {
        foreach (var action in Enum.GetValues<HotkeyAction>()) Release(action);
        _registrar.Pressed -= OnPressed;
    }

    private bool TryRegister(HotkeyAction action)
    {
        if (_bindings[action].RegisteredId is not null) return true;

        var id = IdOf(action, 0);
        if (!_registrar.Register(id, GestureOf(action))) return false;

        _bindings[action] = _bindings[action] with { RegisteredId = id };
        return true;
    }

    private void Release(HotkeyAction action)
    {
        if (_bindings[action].RegisteredId is not { } id) return;

        _registrar.Unregister(id);
        _bindings[action] = _bindings[action] with { RegisteredId = null };
    }

    private void OnPressed(int id)
    {
        foreach (var (action, binding) in _bindings.ToList())
            if (binding.RegisteredId == id) Pressed?.Invoke(action);
    }

    private static int IdOf(HotkeyAction action, int slot) => BaseId + (int)action * 2 + slot;
}
