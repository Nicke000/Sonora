namespace Sonora.Models;

public static class PresetLibrary
{
    public static List<Preset> CreateBuiltins() => new()
    {
        New("平直", "FLAT", "不做任何染色，忠实还原", "#94A3B8", new double[] { 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }),
        New("流行", "POP", "突出人声与节奏，适合华语流行", "#22D3EE", new double[] { 1.0, 1.5, 1.0, -0.5, -1.0, 0, 1.0, 1.5, 2.0, 1.5 }),
        New("摇滚", "ROCK", "更有冲击力的低频与吉他亮度", "#F97316", new double[] { 3.0, 3.0, 1.5, -1.0, -1.5, 0.5, 2.0, 2.5, 3.0, 2.0 }),
        New("低音增强", "BASS", "干净、深沉的超低频提升", "#8B5CF6", new double[] { 7.0, 6.0, 4.0, 1.0, 0, 0, 0, 1.0, 1.0, 0.5 }),
        New("人声清晰", "VOCAL", "削减浑浊低频，提亮齿音与对白", "#34D399", new double[] { -3.0, -2.0, -1.0, 1.0, 2.5, 3.5, 3.0, 1.5, 0, -1.0 }),
        New("古典", "CLASSIC", "宽阔、自然的厅堂平衡", "#EAB308", new double[] { 2.0, 1.5, 0, -1.0, -1.0, 0, 1.0, 1.5, 2.0, 2.0 }),
        New("电子", "EDM", "紧实低频与通透高频", "#EC4899", new double[] { 5.0, 4.0, 1.0, -1.0, 0, 1.0, 2.0, 3.0, 3.5, 2.5 }),
        New("耳机沉浸", "HEADPHONE", "针对头戴耳机的近场补偿", "#A78BFA", new double[] { 3.0, 2.5, 1.0, 0, -0.5, 0, 1.5, 2.5, 3.0, 2.0 }, preampDb: -2),
        New("夜间", "NIGHT", "压低两端，长时间聆听不累", "#64748B", new double[] { -2.0, -1.0, 0, 1.0, 2.0, 2.0, 1.0, 0, -1.0, -2.0 }, preampDb: -1),
        New("影院", "CINEMA", "增强下潜与环绕感", "#F43F5E", new double[] { 6.0, 4.0, 1.0, -1.0, 0, 1.0, 2.0, 3.0, 2.0, 1.0 }, preampDb: -2),
    };

    private static Preset New(string name, string tag, string desc, string accent, double[] gains, double preampDb = 0)
    {
        return new Preset
        {
            Name = name,
            Tag = tag,
            Description = desc,
            Accent = accent,
            Gains = gains,
            PreampDb = preampDb,
            Builtin = true,
            Limiter = true,
        };
    }
}
