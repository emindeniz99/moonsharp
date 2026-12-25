using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using MoonSharp.VsCodeDebugger;

namespace MoonSharp.Commands.Implementations
{
	class DebugCommand : ICommand
	{
		private MoonSharpVsCodeDebugServer m_Debugger;

		public string Name
		{
			get { return "debug"; }
		}

		public void DisplayShortHelp()
		{
			Console.WriteLine("debug - Starts the debug server for Visual Studio Code");
		}

		public void DisplayLongHelp()
		{
			Console.WriteLine("debug - Starts the debug server, to which Visual Studio Code or another client of the Debug Adapter Protocol can attach.");
		}

		public void Execute(ShellContext context, string arguments)
		{
			if (m_Debugger == null)
			{
				m_Debugger = new MoonSharpVsCodeDebugServer().Start();
				m_Debugger.AttachToScript(context.Script, "MoonSharp REPL interpreter");
			}

			Console.WriteLine("The debug server listens at 127.0.0.1:{0}.", m_Debugger.Port);
		}
	}
}
