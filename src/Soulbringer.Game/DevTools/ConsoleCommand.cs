// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.DevTools
{
    // A command handler: args[0] is the command name as typed (without "--"), args[1..] its arguments.
    // Prints its output through console.Print.
    public delegate void ConsoleHandler(DevConsole console, string[] args);

    // One console command: data (name, usage, help, the original command it ports) plus its handler.
    public class ConsoleCommand
    {
        public string Name;          // lower case, without "--"
        public string Usage;         // e.g. "teleport <point | x y>"
        public string Help;          // one line
        public string Original;      // the original's command(s) it stands for, "" when new
        public int MinArgs;          // arguments after the name
        public int MaxArgs;          // -1: any
        public ConsoleHandler Handler;
        // Completes the argument being typed (index 1 = first argument); null: no argument completion.
        public ArgumentCompleter Completer;
    }

    // Returns the candidates for argument `index` of a command (all of them; the registry filters by prefix).
    public delegate string[] ArgumentCompleter(int index);
}
