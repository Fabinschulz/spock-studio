namespace Mariliz.Application.Iac;

public interface IIacDriftScheduleStore
{
    IReadOnlyList<IacDriftSchedule> All();

    void Save(IacDriftSchedule schedule);
}
