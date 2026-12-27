using System;
using System.Collections.Generic;
using System.Reflection;

namespace CommandTerminal
{
	/// <summary>
	/// Command registry and parser. Commands come from static methods with [RegisterCommand] taking CommandArg[],
	/// and from "front" methods named FrontCommand* (CommandArg[]): a [RegisterCommand] method with typed parameters
	/// is only a declaration (argument counts and help) for the front method of the same name.
	/// </summary>
	public class CommandShell
	{
		private const string FRONT = "FRONT";

		private const string COMMAND = "COMMAND";

		private const string FRONT_COMMAND = "FRONTCOMMAND";

		private const BindingFlags METHOD_FLAGS = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;

		private Dictionary<string, CommandInfo> commands = new Dictionary<string, CommandInfo>();

		private List<CommandArg> arguments = new List<CommandArg>();

		public string IssuedErrorMessage { get; private set; }

		public Dictionary<string, CommandInfo> Commands => commands;

		// Only assemblies that can declare commands are scanned: this one and those referencing it.
		public void RegisterCommands()
		{
			Dictionary<string, CommandInfo> rejected_commands = new Dictionary<string, CommandInfo>();
			Assembly own = typeof(CommandShell).Assembly;
			string own_name = own.GetName().Name;
			Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
			for (int a = 0; a < assemblies.Length; a++)
			{
				Assembly assembly = assemblies[a];
				if (assembly != own && !References(assembly, own_name))
				{
					continue;
				}
				Type[] types;
				try
				{
					types = assembly.GetTypes();
				}
				catch (ReflectionTypeLoadException exception)
				{
					types = exception.Types;
				}
				for (int t = 0; t < types.Length; t++)
				{
					if (types[t] != null)
					{
						RegisterCommands(types[t], rejected_commands);
					}
				}
			}
			HandleRejectedCommands(rejected_commands);
		}

		private static bool References(Assembly assembly, string name)
		{
			AssemblyName[] references = assembly.GetReferencedAssemblies();
			for (int i = 0; i < references.Length; i++)
			{
				if (references[i].Name == name)
				{
					return true;
				}
			}
			return false;
		}

		private void RegisterCommands(Type type, Dictionary<string, CommandInfo> rejected_commands)
		{
			MethodInfo[] methods = type.GetMethods(METHOD_FLAGS);
			for (int m = 0; m < methods.Length; m++)
			{
				MethodInfo method = methods[m];
				RegisterCommandAttribute attribute = Attribute.GetCustomAttribute(method, typeof(RegisterCommandAttribute)) as RegisterCommandAttribute;
				if (attribute == null)
				{
					if (!method.Name.StartsWith(FRONT_COMMAND, StringComparison.InvariantCultureIgnoreCase))
					{
						continue;
					}
					attribute = new RegisterCommandAttribute();
				}
				ParameterInfo[] parameters = method.GetParameters();
				string command_name = InferFrontCommandName(method.Name) ?? method.Name;
				if (attribute.Name == null)
				{
					command_name = InferCommandName(command_name);
				}
				else
				{
					command_name = attribute.Name;
				}
				if (parameters.Length != 1 || parameters[0].ParameterType != typeof(CommandArg[]))
				{
					rejected_commands[command_name.ToUpper()] = CommandFromParamInfo(parameters, attribute.Help);
					continue;
				}
				Action<CommandArg[]> proc = (Action<CommandArg[]>)Delegate.CreateDelegate(typeof(Action<CommandArg[]>), method);
				AddCommand(command_name, proc, attribute.MinArgCount, attribute.MaxArgCount, attribute.Help);
			}
		}

		public void RunCommand(string line)
		{
			string remaining = line;
			IssuedErrorMessage = null;
			arguments.Clear();
			while (remaining != "")
			{
				CommandArg argument = EatArgument(ref remaining);
				if (argument.String != "")
				{
					arguments.Add(argument);
				}
			}
			if (arguments.Count == 0)
			{
				return;
			}
			string command_name = arguments[0].String.ToUpper();
			arguments.RemoveAt(0);
			if (!commands.ContainsKey(command_name))
			{
				IssueErrorMessage("Command {0} could not be found", command_name);
				return;
			}
			RunCommand(command_name, arguments.ToArray());
		}

		public void RunCommand(string command_name, CommandArg[] arguments)
		{
			CommandInfo command = commands[command_name];
			int arg_count = arguments.Length;
			string error_message = null;
			int required_arg = 0;
			if (arg_count < command.min_arg_count)
			{
				error_message = command.min_arg_count == command.max_arg_count ? "exactly" : "at least";
				required_arg = command.min_arg_count;
			}
			else if (command.max_arg_count > -1 && arg_count > command.max_arg_count)
			{
				error_message = command.min_arg_count == command.max_arg_count ? "exactly" : "at most";
				required_arg = command.max_arg_count;
			}
			if (error_message != null)
			{
				string plural_fix = required_arg == 1 ? "" : "s";
				IssueErrorMessage("{0} requires {1} {2} argument{3}", command_name, error_message, required_arg, plural_fix);
				return;
			}
			command.proc(arguments);
		}

		public void AddCommand(string name, CommandInfo info)
		{
			name = name.ToUpper();
			if (commands.ContainsKey(name))
			{
				IssueErrorMessage("Command {0} is already defined.", name);
				return;
			}
			commands.Add(name, info);
		}

		public void AddCommand(string name, Action<CommandArg[]> proc, int min_arg_count = 0, int max_arg_count = -1, string help = "")
		{
			AddCommand(name, new CommandInfo
			{
				proc = proc,
				min_arg_count = min_arg_count,
				max_arg_count = max_arg_count,
				help = help
			});
		}

		public void IssueErrorMessage(string format, params object[] message)
		{
			IssuedErrorMessage = string.Format(format, message);
		}

		private string InferCommandName(string method_name)
		{
			int index = method_name.IndexOf(COMMAND, StringComparison.InvariantCultureIgnoreCase);
			return index >= 0 ? method_name.Remove(index, COMMAND.Length) : method_name;
		}

		// Null when the name has no "Front" part.
		private string InferFrontCommandName(string method_name)
		{
			int index = method_name.IndexOf(FRONT, StringComparison.InvariantCultureIgnoreCase);
			return index >= 0 ? method_name.Remove(index, FRONT.Length) : null;
		}

		// A typed declaration completes the front command of the same name (its argument counts and help).
		private void HandleRejectedCommands(Dictionary<string, CommandInfo> rejected_commands)
		{
			foreach (KeyValuePair<string, CommandInfo> command in rejected_commands)
			{
				if (commands.TryGetValue(command.Key, out CommandInfo front))
				{
					commands[command.Key] = new CommandInfo
					{
						proc = front.proc,
						min_arg_count = command.Value.min_arg_count,
						max_arg_count = command.Value.max_arg_count,
						help = command.Value.help
					};
				}
				else
				{
					IssueErrorMessage("{0} is missing a front command.", command);
				}
			}
		}

		private CommandInfo CommandFromParamInfo(ParameterInfo[] parameters, string help)
		{
			int optional_args = 0;
			for (int i = 0; i < parameters.Length; i++)
			{
				if (parameters[i].IsOptional)
				{
					optional_args++;
				}
			}
			return new CommandInfo
			{
				proc = null,
				min_arg_count = parameters.Length - optional_args,
				max_arg_count = parameters.Length,
				help = help
			};
		}

		private CommandArg EatArgument(ref string s)
		{
			CommandArg arg = default;
			int space_index = s.IndexOf(' ');
			if (space_index >= 0)
			{
				arg.String = s.Substring(0, space_index);
				s = s.Substring(space_index + 1);
			}
			else
			{
				arg.String = s;
				s = "";
			}
			return arg;
		}
	}
}
