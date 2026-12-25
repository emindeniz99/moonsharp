using System;
using System.ComponentModel;

namespace JsEngine
{
	// A function of a script, held by C#.
	[EditorBrowsable(EditorBrowsableState.Never)]
	public sealed class JsFunctionHandle
	{
		public JsScript Script { get; }
		internal readonly Runtime Runtime;
		internal readonly JsFunction Function;
		Func<JsFunctionHandle, Delegate> m_Make;
		Delegate m_Delegate;
		JsFunctionHandle m_Next; // for another delegate type

		internal JsFunctionHandle(JsScript script, JsFunction function)
		{
			Script = script;
			Function = function;
			Runtime = script.Runtime;
		}

		// The same delegate for the same function, so that C# can remove what it added.
		internal Delegate To(Func<JsFunctionHandle, Delegate> make)
		{
			JsFunctionHandle h = this;

			while (!ReferenceEquals(h.m_Make, make))
			{
				if (h.m_Make == null)
				{
					h.m_Make = make;
					h.m_Delegate = make(this);
				}
				else
					h = h.m_Next ?? (h.m_Next = new JsFunctionHandle(Script, Function));
			}

			return h.m_Delegate;
		}
	}

	// A call from C# to a script, for generated code: the arguments, Run, one End. An error of the script is a JsException.
	[EditorBrowsable(EditorBrowsableState.Never)]
	public struct JsInvoke
	{
		readonly JsFunctionHandle m_Handle; // the only reference, as in JsCall
		readonly int m_At, m_Count;
		readonly bool m_Outermost;

		public JsInvoke(JsFunctionHandle f, int count)
		{
			m_Handle = f;
			m_Count = count;
			m_At = m_Handle.Runtime.Open(count, out m_Outermost);
		}

		public void Set(int k, double value) { m_Handle.Runtime.Stack[m_At + 1 + k].SetNumber(double.IsNaN(value) ? double.NaN : value); }
		public void Set(int k, bool value) { m_Handle.Runtime.Stack[m_At + 1 + k].SetBoolean(value); }

		public void Set(int k, string value)
		{
			if (value == null)
				m_Handle.Runtime.Stack[m_At + 1 + k].SetEmpty(Tag.Null);
			else
			{
				m_Handle.Runtime.Charge(24 + 2 * value.Length);
				m_Handle.Runtime.Stack[m_At + 1 + k].SetObject(Tag.String, value);
			}
		}

		public void SetObject(int k, object value)
		{
			if (value == null)
				m_Handle.Runtime.Stack[m_At + 1 + k].SetEmpty(Tag.Null);
			else
				m_Handle.Runtime.Stack[m_At + 1 + k].SetObject(Tag.Object, m_Handle.Script.ObjectOf(value));
		}

		public JsFields SetStruct(int k, JsStruct s)
		{
			PlainObject o = m_Handle.Runtime.MakeStruct(s);
			m_Handle.Runtime.Stack[m_At + 1 + k].SetObject(Tag.Object, o);
			return new JsFields(s, o);
		}

		internal void SetThis(Value value) { m_Handle.Runtime.Stack[m_At].Set(ref value); }

		public void Run()
		{
			if (!m_Handle.Runtime.Call(m_Handle.Function, m_At, m_Count, m_At))
				throw m_Handle.Runtime.Leave(m_At, m_Outermost);
		}

		public void End() { m_Handle.Runtime.Close(m_At, m_Outermost); }

		public double EndAsNumber()
		{
			Value v = Take();
			return v.IsNumber ? v.Number : throw Wrong("a number", v);
		}

		public double EndAsWhole(double least, double most)
		{
			Value v = Take();
			return v.IsNumber && v.Number >= least && v.Number <= most && v.Number == Math.Floor(v.Number) ? v.Number
				: throw Wrong("a whole number from " + Numerals.ToText(least) + " to " + Numerals.ToText(most), v);
		}

		public bool EndAsBoolean()
		{
			Value v = Take();
			return v.IsBoolean ? v.IsTrue : throw Wrong("true or false", v);
		}

		public string EndAsString()
		{
			Value v = Take();
			return v.IsText ? Rope.TextOf(v.Object) : v.IsNullish ? null : throw Wrong("a text", v);
		}

		// The C# object of what the script returned; null for null and undefined.
		public object EndAsObject()
		{
			Value v = Take();
			return v.IsObject && ((PlainObject)v.Object).Data != null ? ((PlainObject)v.Object).Data : v.IsNullish ? null : throw Wrong("an object of C#", v);
		}

		public JsFields EndAsStruct(JsStruct s)
		{
			Value v = Take();
			return v.IsObject ? new JsFields(s, (PlainObject)v.Object) : throw Wrong("a " + s.Name, v);
		}

		internal string EndAsText()
		{
			Value v = m_Handle.Runtime.Stack[m_At];
			string text;

			if (!m_Handle.Runtime.ToText(ref v, out text))
				throw m_Handle.Runtime.Leave(m_At, m_Outermost);

			End();
			return text;
		}

		// For a result of another class than the delegate says, or an error in a field.
		public JsException Wrong(string wanted) { return m_Handle.Runtime.WrongResult("the function " + m_Handle.Function.Name + " did not return " + wanted); }

		JsException Wrong(string wanted, Value v)
		{
			return Wrong(wanted + " but " + (v.IsUndefined ? "nothing" : v.HasProperties ? "an object" : m_Handle.Runtime.TextOf(v)));
		}

		Value Take()
		{
			Value v = m_Handle.Runtime.Stack[m_At];
			End();
			return v;
		}
	}
}
