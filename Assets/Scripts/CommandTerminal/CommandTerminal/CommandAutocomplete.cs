using System.Collections.Generic;

namespace CommandTerminal
{
	public class CommandAutocomplete
	{
		private List<string> known_words = new List<string>();

		private List<string> buffer = new List<string>();

		public void Register(string word)
		{
			known_words.Add(word.ToLowerInvariant());
		}

		// Words starting with the last word of `text`; `text` keeps everything before that word.
		public string[] Complete(ref string text)
		{
			string partial_word = EatLastWord(ref text).ToLowerInvariant();
			buffer.Clear();
			for (int i = 0; i < known_words.Count; i++)
			{
				string known = known_words[i];
				if (known.StartsWith(partial_word))
				{
					buffer.Add(known);
				}
			}
			return buffer.ToArray();
		}

		private string EatLastWord(ref string text)
		{
			int last_space = text.LastIndexOf(' ');
			string result = text.Substring(last_space + 1);
			text = text.Substring(0, last_space + 1);
			return result;
		}
	}
}
