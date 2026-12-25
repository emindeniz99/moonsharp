using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace MoonSharp.SourceGenerator
{
	/// <summary>
	/// The types that the members of an assembly use, in one array for all descriptors: a <c>typeof</c> is 50 to 80 bytes of
	/// code as IL2CPP compiles it, and each class has its int, string and object. The texts name a type by its number.
	/// </summary>
	sealed class TypeTable
	{
		readonly Dictionary<string, int> m_Uses = new Dictionary<string, int>(System.StringComparer.Ordinal);
		List<string> m_Types;

		public int Count { get { return m_Types.Count; } }

		/// <summary>The number of a type, written as an expression. Until <see cref="Finish"/> it only counts.</summary>
		public int NumberOf(string type)
		{
			int uses;
			m_Uses.TryGetValue(type, out uses);

			if (m_Types != null)
				return uses;

			m_Uses[type] = uses + 1;
			return 0;
		}

		/// <summary>Orders the types: by use, since a small number is one byte in a text, and those with a descriptor at the end.</summary>
		public void Finish(IEnumerable<string> described)
		{
			string[] last = described.ToArray();
			m_Types = m_Uses.OrderByDescending(p => p.Value).ThenBy(p => p.Key, System.StringComparer.Ordinal).Select(p => p.Key).Except(last).Concat(last).ToList();

			for (int i = 0; i < m_Types.Count; i++)
				m_Uses[m_Types[i]] = i;
		}

		public void Emit(StringBuilder w, string attribute)
		{
			w.Append("\n\t\t").Append(attribute).Append("\n\t\tstatic global::System.Type[] Types()\n\t\t{\n");
			w.Append("\t\t\tvar types = new global::System.Type[").Append(m_Types.Count).Append("];\n");

			for (int i = 0; i < m_Types.Count; i++)
				w.Append("\t\t\tPut(types, ").Append(i).Append(", ").Append(m_Types[i]).Append(");\n");

			// Of its own: on IL2CPP the store has three checks and a write barrier, each time.
			w.Append("\t\t\treturn types;\n\t\t}\n\n\t\tstatic void Put(global::System.Type[] types, int i, global::System.Type type)\n\t\t{\n\t\t\ttypes[i] = type;\n\t\t}\n");
		}
	}
}
