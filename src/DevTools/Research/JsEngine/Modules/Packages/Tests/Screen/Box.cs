using System;
using System.Collections.Generic;
using System.Text;
using JsEngine;

// What Preact and React draw on: a tree of boxes and texts in C#, which knows nothing of a browser. In a game it would make buttons and labels.
[JsExport]
public partial class Box
{
	readonly List<Box> m_Children = new List<Box>();
	readonly SortedDictionary<string, string> m_Attributes = new SortedDictionary<string, string>(StringComparer.Ordinal);
	readonly Dictionary<string, JsValue> m_Listeners = new Dictionary<string, JsValue>();

	[JsHidden] public static int Changes; // of the whole tree: a renderer that draws everything anew would show here

	public Box(string type) { Type = type; }

	public string Type { get; }
	public Box Parent { get; private set; }

	string m_Text = "";

	public string Text
	{
		get { return m_Text; }
		set { m_Text = value; Changes++; }
	}

	public Box FirstChild { get { return m_Children.Count > 0 ? m_Children[0] : null; } }

	public Box NextSibling
	{
		get
		{
			int at = Parent != null ? Parent.m_Children.IndexOf(this) + 1 : 0;
			return at > 0 && at < Parent.m_Children.Count ? Parent.m_Children[at] : null;
		}
	}

	// before: null for the end.
	public void Insert(Box child, Box before)
	{
		if (child.Parent != null)
			child.Parent.m_Children.Remove(child);

		if (before != null && before.Parent != this)
			throw new ArgumentException("the box to insert before is not in this one");

		m_Children.Insert(before != null ? m_Children.IndexOf(before) : m_Children.Count, child);
		child.Parent = this;
		Changes++;
	}

	public void Remove(Box child)
	{
		if (!m_Children.Remove(child))
			throw new ArgumentException("the box is not in this one");

		child.Parent = null;
		Changes++;
	}

	public void Set(string name, JsValue value)
	{
		Changes++;

		if (value.IsNullish || value.Type == JsType.Boolean && !value.AsBoolean())
			m_Attributes.Remove(name);
		else
			m_Attributes[name] = value.ToString();
	}

	public void Listen(string type, JsValue listener)
	{
		if (listener.Type == JsType.Function)
			m_Listeners[type] = listener;
		else
			m_Listeners.Remove(type);
	}

	// ---- for the game ----

	[JsHidden]
	public Box Find(string type, string text = null)
	{
		if (Type == type && (text == null || Content().Contains(text)))
			return this;

		foreach (Box child in m_Children)
		{
			Box found = child.Find(type, text);

			if (found != null)
				return found;
		}

		return null;
	}

	string Content()
	{
		string all = Text;

		foreach (Box child in m_Children)
			all += child.Content();

		return all;
	}

	// Somebody touches it: the listeners of this box and of those around it.
	[JsHidden]
	public void Touch(Engine engine)
	{
		for (Box b = this; b != null; b = b.Parent)
		{
			JsValue listener;

			if (!b.m_Listeners.TryGetValue("click", out listener))
				continue;

			JsValue e = engine.NewObject();
			e.Set("type", "click");
			listener.Invoke("call", engine.Export(b), e);
		}
	}

	[JsHidden]
	public string Draw()
	{
		var text = new StringBuilder();
		Draw(text, "");
		return text.ToString();
	}

	void Draw(StringBuilder text, string indent)
	{
		if (Type == "text")
		{
			text.Append(indent).Append('"').Append(Text).Append("\"\n");
			return;
		}

		text.Append(indent).Append(Type);

		foreach (KeyValuePair<string, string> one in m_Attributes)
			text.Append(' ').Append(one.Key).Append('=').Append(one.Value);

		text.Append('\n');

		foreach (Box child in m_Children)
			child.Draw(text, indent + "  ");
	}
}
