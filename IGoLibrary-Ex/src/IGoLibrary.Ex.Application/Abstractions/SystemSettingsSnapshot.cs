using IGoLibrary.Ex.Domain.Enums;
using IGoLibrary.Ex.Application.Configuration;

namespace IGoLibrary.Ex.Application.Abstractions;

public sealed record SystemSettingsSnapshot(
    bool MinimizeToTray,
    bool PreventSystemSleepWhileTasksActive,
    bool LaunchOnStartup,
    bool RememberMainViewSize,
    bool TraceIntGraphQlOverridesEnabled,
    bool CheckUpdatesOnStartup,
    int RequestTimeoutSeconds,
    int NetworkMaxRetries,
    NetworkProxyMode NetworkProxyMode,
    string NetworkManualProxyUrl,
    ThemePreferences Theme,
    HomeReservationProgressSettings HomeReservationProgress,
    HomeCookieProgressSettings HomeCookieProgress,
    GrabReservationStrategy GrabReservationStrategy,
    bool OptimalGrabStrategyReminderEnabled,
    bool AutoReleaseEnabled,
    int AutoReleaseLeadSeconds,
    TaskEventAlertSettings TaskEventAlerts);
