using System.Threading;

namespace MoonSharp.Interpreter.Execution.VM
{
	/// <summary>
	/// The numbers of the table constructors that name their fields, { x = 1, y = 2 }, and of the tables that a field cache
	/// knows (<see cref="Table.Shape"/>). All tables of one constructor have its number until their entries change, so a cache
	/// that saw one of them knows them all. That of a constructor is negative.
	/// </summary>
	internal static class ConstructorSites
	{
		static int s_Last;

		// Constructors with a table that got another key later, each at the place of its number: the next tables get room for more.
		// Two at one place forget each other, and then a table is only larger or copied once more. The same is true of threads.
		static readonly int[] s_Grown = new int[256];

		internal static int NextId()
		{
			int id;

			do id = Interlocked.Increment(ref s_Last) & int.MaxValue;
			while (id == 0);

			return id;
		}

		internal static void HasGrown(int site)
		{
			s_Grown[site & 255] = site;
		}

		internal static bool Grows(int site)
		{
			return s_Grown[site & 255] == site;
		}
	}
}
