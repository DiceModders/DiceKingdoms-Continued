using DiceKingdoms.Interface;

namespace DiceKingdoms.Meta
{
	public class SettingInterfaceEnumLanguage : SettingInterfaceEnum<GameSettings.Language>
	{
		// Rebuild: the built-in Ukrainian translation is partly machine-made; its menu entry says so in every language.
		public const string UKRAINIAN_LABEL = "Українська (частково ШІ)";

		protected override StructuredText Label(string prefix, GameSettings.Language value)
		{
			if (value == GameSettings.Language.UKRAINIAN)
				return new StructuredText(new ITextElement[] { new ITextElement.Raw { value = UKRAINIAN_LABEL } });
			return base.Label(prefix, value);
		}
	}
}
