using Godot;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KnowledgeStage
{
    // These are things the demon knows, including scraps of unfamiliar scripts.
    // Language selection applies to the actual game UI and the untouched cards.
    private static readonly string[][] Vocabulary =
    [
        ["轮回","Oracle","祈り","Θεός","Karma","圣约","Dharma","禊","禅","Credo","Nirvāṇa","福音","Rite","梵音","朝聖","祈願"],
        ["Haiku","乡愁","λόγος","人間","Myth","悲劇","Poème","Saga","隐喻","自由","Exile","詩学","Arte","俳句","夢","Слово"],
        ["ローマ","长安","Giza","Maya","漢","Sumer","甲骨文","Киев","殷周","Ur","唐","Roma","絲路","Edo","大航海","秦"],
        ["Gène","細胞","孢子","DNA","酵素","潮汐","Rift","菌糸","Atom","群落","海溝","Clade","共生","Spore","Орбита","基因"],
        ["Łɨŋ","∰⟂","ΣλΞ","∵∴","◇∧◇","Ω:ζ","ψ°ϟ","⊗∇","Uʔa","∀⊥","≈≡≈","∫Ω","⋮∧●","Θμ◊","∼∞◌","ƛ∆∴"],
        ["語根","-ness","前缀","Stem","派生","Morph","複合","音位","-tion","Umlaut","接尾辞","词素","-logy","Re-","屈折","変格"],
        ["∫dx","Prime","素数","行列","π","√2","i²=−1","∑n²","极限","Proof","無限","Δx","虚数","∞","φ","∂f"],
        ["Spin","重力","E=mc²","熵增","Quark","熱死","hν","磁場","光锥","波動","F=ma","相变","Zeit","Квант","光速","Vacuum"]
    ];
    private string[] _facts = [];
    private void Words()
    {
        var facts = new List<string>();
        if (_me is { } player)
        {
            facts.Add($"{player.Creature.CurrentHp}/{player.Creature.MaxHp}");
            facts.Add($"{player.Gold} G");
            facts.Add($"HP {player.Creature.CurrentHp}");
            facts.Add($"×{player.Deck.Cards.Count}");
            facts.Add($"ACT {player.RunState.CurrentActIndex + 1}");
            facts.Add($"F {player.RunState.TotalFloor}");
        }
        facts.Add($"HP {_enemy.Creature.CurrentHp}");
        facts.Add($"×{_enemy.CombatState!.Players.Count}");
        _facts = facts.ToArray();
    }
    private string Word(int ordinal)
    {
        var group = ordinal % 9;
        var list = group == 8 ? _facts : Vocabulary[group];
        return list[(ordinal / 9 + group * 3) % list.Length];
    }
}
