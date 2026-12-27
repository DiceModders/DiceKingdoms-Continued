using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using UnityEngine;

namespace CommandTerminal
{
	public static class BuiltinCommands
	{
		[RegisterCommand(null, Help = "Does nothing")]
		private static void CommandNoop(CommandArg[] args)
		{
		}

		[RegisterCommand(null, Help = "Clears the Command Console", MaxArgCount = 0)]
		private static void CommandClear(CommandArg[] args)
		{
			Terminal.Buffer.Clear();
		}

		[RegisterCommand(null, Help = "Lists all Commands or displays help documentation of a Command", MaxArgCount = 1)]
		private static void CommandHelp(CommandArg[] args)
		{
			if (args.Length == 0)
			{
				foreach (KeyValuePair<string, CommandInfo> command in Terminal.Shell.Commands)
				{
					Terminal.Log(TerminalLogType.ShellMessage, "{0}: {1}", command.Key.PadRight(16), command.Value.help);
				}
				return;
			}
			string command_name = args[0].String.ToUpper();
			if (!Terminal.Shell.Commands.TryGetValue(command_name, out CommandInfo info))
			{
				Terminal.Shell.IssueErrorMessage("Command {0} could not be found.", command_name);
				return;
			}
			if (info.help == null)
			{
				Terminal.Log(TerminalLogType.ShellMessage, "{0} does not provide any help documentation.", command_name);
			}
			else
			{
				Terminal.Log(TerminalLogType.ShellMessage, info.help);
			}
		}

		[RegisterCommand(null, Help = "Times the execution of a Command", MinArgCount = 1)]
		private static void CommandTime(CommandArg[] args)
		{
			Stopwatch stopwatch = new Stopwatch();
			stopwatch.Start();
			Terminal.Shell.RunCommand(JoinArguments(args));
			stopwatch.Stop();
			Terminal.Log(TerminalLogType.ShellMessage, "Time: {0}ms", (double)stopwatch.ElapsedTicks / 10000.0);
		}

		[RegisterCommand(null, Help = "Outputs message")]
		private static void CommandPrint(CommandArg[] args)
		{
			Terminal.Log(TerminalLogType.ShellMessage, JoinArguments(args));
		}

		[RegisterCommand(null, Help = "Quits running Application", MaxArgCount = 0)]
		private static void CommandQuit(CommandArg[] args)
		{
			Application.Quit();
		}

		private static string JoinArguments(CommandArg[] args)
		{
			StringBuilder sb = new StringBuilder();
			int arg_length = args.Length;
			for (int i = 0; i < arg_length; i++)
			{
				sb.Append(args[i].String);
				if (i < arg_length - 1)
				{
					sb.Append(" ");
				}
			}
			return sb.ToString();
		}
	}
}
