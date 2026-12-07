namespace GameClock.Core;

/// <summary>종료 예약의 진행 단계.</summary>
public enum ShutdownPhase { Idle, Armed, Warning, Emphasis, Countdown, ShuttingDown }

/// <summary>알림 종류. 선언 순서가 임박한 정도(뒤로 갈수록 임박)다.</summary>
public enum AlertKind { Warn, TwoMin, Sec60, Sec30, Sec10 }
