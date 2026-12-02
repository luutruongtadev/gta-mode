using System;
using GtaMods.Shared;

// Test chữ thao tác gắn vào vật (WorldPrompt): giữ phím, chọn vòng, vòng chấm, độ mờ theo khoảng cách.
internal static class PromptTests
{
    public static void Run(Action<bool, string> check)
    {
        Console.WriteLine("Chu thao tac (cop xe kieu GTA 6):");
        check(PromptRules.HoldProgress(0, 4000) == 0f && PromptRules.HoldProgress(2000, 4000) == 0.5f && PromptRules.HoldProgress(9000, 4000) == 1f
              && PromptRules.HoldProgress(-5, 4000) == 0f && PromptRules.HoldProgress(10, 0) == 1f, "giu phim: tien do 0..1, khong vuot");
        check(PromptRules.Step(0, 1, 4) == 1 && PromptRules.Step(3, 1, 4) == 0 && PromptRules.Step(0, -1, 4) == 3 && PromptRules.Step(2, 0, 0) == 0,
              "chon dong: vong lai dau / cuoi");
        int lit = 0;
        for (int i = 0; i < 24; i++) if (PromptRules.DotLit(i, 24, 0.5f)) lit++;
        check(lit == 12 && PromptRules.DotLit(0, 24, 0.05f) && !PromptRules.DotLit(23, 24, 0.9f) && PromptRules.DotLit(23, 24, 1f), "vong cham: sang dung so cham theo tien do");
        PromptRules.DotPosition(0, 24, out float x0, out float y0);
        PromptRules.DotPosition(6, 24, out float x6, out float y6);
        check(Math.Abs(x0) < 1e-4 && Math.Abs(y0 + 1f) < 1e-4 && Math.Abs(x6 - 1f) < 1e-4 && Math.Abs(y6) < 1e-4, "vong cham: bat dau o dinh, chay theo chieu kim dong ho");
        check(PromptRules.DistanceAlpha(1f, 2f, 4f) == 255 && PromptRules.DistanceAlpha(3f, 2f, 4f) == 127 && PromptRules.DistanceAlpha(5f, 2f, 4f) == 0,
              "do mo theo khoang cach");
    }
}
