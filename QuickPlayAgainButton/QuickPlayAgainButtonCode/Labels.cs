using MegaCrit.Sts2.Core.Localization;

namespace QuickPlayAgainButton.QuickPlayAgainButtonCode;

/// <summary>
/// Button text in the game's current language. Kept in code so the mod needs no .pck.
/// </summary>
internal static class Labels
{
    private static readonly Dictionary<string, (string PlayAgain, string CharacterSelect)> ByLanguage = new()
    {
        ["eng"] = ("Play Again", "Character Select"),
        ["deu"] = ("Nochmal spielen", "Charakterwahl"),
        ["esp"] = ("Jugar de nuevo", "Elegir personaje"),
        ["fra"] = ("Rejouer", "Choix du personnage"),
        ["ind"] = ("Main Lagi", "Pilih Karakter"),
        ["ita"] = ("Gioca ancora", "Scegli personaggio"),
        ["jpn"] = ("もう一度プレイ", "キャラクター選択"),
        ["kor"] = ("다시 하기", "캐릭터 선택"),
        ["pol"] = ("Zagraj ponownie", "Wybór postaci"),
        ["ptb"] = ("Jogar Novamente", "Escolher Personagem"),
        ["rus"] = ("Играть снова", "Выбор персонажа"),
        ["spa"] = ("Jugar otra vez", "Elegir personaje"),
        ["tha"] = ("เล่นอีกครั้ง", "เลือกตัวละคร"),
        ["tur"] = ("Tekrar Oyna", "Karakter Seçimi"),
        ["zhs"] = ("再来一局", "选择角色"),
        ["zht"] = ("再來一局", "選擇角色"),
    };

    public static string PlayAgain => Current.PlayAgain;

    public static string CharacterSelect => Current.CharacterSelect;

    private static (string PlayAgain, string CharacterSelect) Current =>
        ByLanguage.GetValueOrDefault(LocManager.Instance.Language, ByLanguage["eng"]);
}
