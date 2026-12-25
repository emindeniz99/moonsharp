namespace JsEngine
{
	/// <summary>
	/// Where the time of the scripts goes, from <see cref="Engine.StartProfiling"/>: by function and by line, with the functions of C# that scripts call and with the garbage.
	/// Use it on the thread of the engine; it can be read while it goes on.
	/// </summary>
	public sealed class JsProfile
	{
		readonly Runtime.Profiler m_Profiler;

		internal JsProfile(Runtime.Profiler profiler) { m_Profiler = profiler; }

		/// <summary>The time in scripts so far, with the C# that they called and without the time between the calls from C#.</summary>
		public double Milliseconds { get { return m_Profiler.Milliseconds; } }

		/// <summary>Ends it. What was found stays, and scripts run as before.</summary>
		public void Stop() { m_Profiler.Stop(); }

		/// <summary>The ten functions that take the most time, as a table for a log.</summary>
		public override string ToString() { return ToString(10); }

		/// <summary>A table of the functions that take the most time by themselves, with their most expensive lines.</summary>
		public string ToString(int count) { return m_Profiler.Table(count); }

		/// <summary>The text of a .cpuprofile file, which VS Code opens, and the page Performance of Chrome's developer tools.</summary>
		/// <param name="folder">The whole path of the folder that the names of the scripts start from: VS Code then opens a function that is clicked.</param>
		public string ToCpuProfile(string folder = null) { return m_Profiler.CpuProfile(folder); }
	}

	public sealed partial class Engine
	{
		/// <summary>
		/// Finds out which functions and lines take the time, until <see cref="JsProfile.Stop"/>. It looks about 1,000 times a second, so let some hundred frames go by. Before and after it
		/// scripts run as fast as ever, and a program that never calls this method does not contain the code.
		/// </summary>
		public JsProfile StartProfiling() { return new JsProfile(new Runtime.Profiler(Used)); }
	}
}
