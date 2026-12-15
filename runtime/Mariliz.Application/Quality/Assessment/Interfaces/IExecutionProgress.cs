namespace Mariliz.Application.Quality.Assessment;

public interface IExecutionProgress
{
    void ScenarioStarted(int index, int total, PlanScenario scenario);

    void ScenarioFinished(ScenarioResult result);
}
