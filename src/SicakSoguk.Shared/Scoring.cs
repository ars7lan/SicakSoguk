namespace SicakSoguk.Shared;

public static class Scoring
{
    public static int PointsFor(Temperature t, int remainingSeconds) => t switch
    {
        Temperature.Exact => 1000 + (remainingSeconds * 20),
        Temperature.VeryHot => 300,
        Temperature.Hot => 200,
        Temperature.Warm => 100,
        Temperature.Cool => 50,
        Temperature.Ice => 10,
        _ => 0
    };
}
