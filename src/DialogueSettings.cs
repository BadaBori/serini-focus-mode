using System;
using System.Linq;
using System.Text.Json.Serialization;

namespace FocusMode;

internal enum UnlockOpeningMode { Random, Standard, Stretch }

internal sealed class DialogueSettings
{
    private const string OriginalBlocked = "어라, {앱}? 지금은 내가 자물쇠를 맡고 있어.\n{앱}은 잠깐 쉬는 중이야. 하던 것부터 마저 할까?\n앗, {앱}은 지금 잠금 시간. 나중에 다시 만나.";
    private const string OriginalLocked = "자, 집중할 시간이야. 자물쇠는 내가 맡을게.\n준비됐어? 지금부터 딱 하나만 끝내자.";
    private const string OriginalUnlocked = "잠금이 풀렸어. 수고했어.\n자물쇠 열었어. 잠깐 숨 돌려도 돼.";
    private const string PreviousBlocked = "흐흥~내가 막아줬어!";
    private const string PreviousLocked = "내가 막아줄께?";
    private const string PreviousUnlocked = "안 돼...!";
    private const string DefaultBlocked = PreviousBlocked + "\n{앱}은 잠시 내가 맡아둘게.\n아직 약속한 시간이야. 하던 것부터 마저 할까?";
    private const string DefaultLocked = PreviousLocked + "\n집중할 시간이야. 자물쇠는 내가 맡을게.\n시간 됐어. 오늘은 뭐부터 할까?";
    private const string DefaultUnlocked = PreviousUnlocked + "\n벌써 시간이 다 됐네. 수고했어.\n자물쇠 열었어. 잠깐 쉬고 올래?";
    private const string DefaultStretchOpening = "어라? 벌써 잠금을 풀려고?";
    private const string PreviousKeptLine = "아이 착하다~, 잘해써! 세리니가 사랑해!";
    private const string PreviousKeptLines = "아이 착하다~ 세리니가 사랑해!\n잘해써! 세리니가 사랑해!";
    private static readonly string[] DefaultKept =
    [
        "아이 착해.\n응응, 화이팅하자?",
        "헤헤, 잘해써.\n우리 더 잘할 수 있을꺼야. 세린이는 믿어.",
        "아이 착하다~ 세리니가 사랑해!\n잘해써! 세리니가 칭찬해줄께!",
    ];
    private static readonly string[] DefaultStages =
    [
        "안 돼~ 우리 약속했잖아?",
        "진짜로 하게?",
        "안돼안돼! 포기하면 안 돼!",
        "바보바보멍청이!",
        "...세린이 삐졌어. 세린이는 이제 갈꺼야.",
    ];

    public bool Enabled { get; set; } = true;
    public string Blocked { get; set; } = DefaultBlocked;
    public string Locked { get; set; } = DefaultLocked;
    public string Unlocked { get; set; } = DefaultUnlocked;
    public string[] Kept { get; set; } = [.. DefaultKept];
    public string[] Stages { get; set; } = [.. DefaultStages];
    public UnlockOpeningMode UnlockOpening { get; set; } = UnlockOpeningMode.Random;
    public string[] StretchStages { get; set; } = [];

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? StretchOpeningLine { get; set; }

    public void Normalize()
    {
        Blocked = RefreshDefault(Blocked, OriginalBlocked, PreviousBlocked, DefaultBlocked);
        Locked = RefreshDefault(Locked, OriginalLocked, PreviousLocked, DefaultLocked);
        Unlocked = RefreshDefault(Unlocked, OriginalUnlocked, PreviousUnlocked, DefaultUnlocked);
        Kept = NormalizeLines(Kept, DefaultKept)
            .Select((lines, index) => RefreshDefault(lines, PreviousKeptLine, PreviousKeptLines, DefaultKept[index])
                .Replace("칭한해주께", "칭찬해줄께", StringComparison.Ordinal)
                .Replace("칭한해줄께", "칭찬해줄께", StringComparison.Ordinal))
            .ToArray();
        Stages = NormalizeLines(Stages, DefaultStages);
        if (!Enum.IsDefined(UnlockOpening))
        {
            UnlockOpening = UnlockOpeningMode.Random;
        }
        StretchStages = GetStretchStages();
        StretchOpeningLine = null;
    }

    public bool PickStretchPreset() => UnlockOpening switch
    {
        UnlockOpeningMode.Stretch => true,
        UnlockOpeningMode.Random => Random.Shared.Next(2) == 1,
        _ => false,
    };

    public string[] GetStretchStages()
    {
        string[] saved = StretchStages ?? [];
        return Stages.Select((line, stage) =>
        {
            if (stage < saved.Length && saved[stage] is { } savedLine)
            {
                return savedLine;
            }
            return stage == 0 ? StretchOpeningLine ?? DefaultStretchOpening : line;
        }).ToArray();
    }

    private static string[] NormalizeLines(string[]? saved, string[] defaults) =>
        defaults.Select((line, index) => saved is not null && index < saved.Length ? saved[index] ?? line : line).ToArray();

    private static string RefreshDefault(string? saved, string original, string previous, string current)
    {
        string? normalized = saved?.ReplaceLineEndings("\n");
        return normalized is null || normalized == original || normalized == previous ? current : saved!;
    }

    public static string? Pick(string? text, string? app = null, string? time = null, string? previous = null)
    {
        string[] lines = (text ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(line => line.Replace("{앱}", app ?? "{앱}", StringComparison.Ordinal)
                .Replace("{시간}", time ?? "{시간}", StringComparison.Ordinal))
            .Distinct(StringComparer.Ordinal).ToArray();
        if (lines.Length > 1 && previous is not null)
        {
            lines = lines.Where(line => line != previous).ToArray();
        }
        return lines.Length > 0 ? lines[Random.Shared.Next(lines.Length)] : null;
    }
}
