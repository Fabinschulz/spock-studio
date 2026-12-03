namespace Mariliz.Application.Settings;

/// <summary>Quais avisos do sistema operacional a pessoa quer receber.</summary>
public sealed record NotificationPreferences(
    bool Approval = true,
    bool RoutineFailed = true,
    bool SyncFinished = false);

public interface INotificationPreferenceStore
{
    NotificationPreferences Get();

    NotificationPreferences Save(NotificationPreferences preferences);
}
