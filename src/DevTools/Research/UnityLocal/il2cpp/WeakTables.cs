// Weak references come and go, and their number grows from 8 to more than 1,000, so that the collector replaces its table of them
// eight times: a program for GcCheck.cpp, which looks into the present table and must not judge the ones before it.
using System;
using System.Collections.Generic;

static class Program
{
	class Thing { public Thing Next; public int Value; }

	static int Main()
	{
		var random = new Random(5);
		var weak = new List<WeakReference>();
		var strong = new List<Thing>();
		int wrong = 0;

		for (int i = 0; i < 40000; i++)
		{
			var thing = new Thing { Value = i };
			strong.Add(thing);
			weak.Add(new WeakReference(thing));

			if (weak.Count > 8 + i / 30)
			{
				int k = random.Next(weak.Count);
				weak.RemoveAt(k);
				strong.RemoveAt(k);
			}

			for (int k = 0; k < 20; k++)
				if (new Thing { Next = thing }.Next.Value != i)
					wrong++;

			for (int k = 0; i % 50 == 0 && k < weak.Count; k++)
				if (!ReferenceEquals(weak[k].Target, strong[k]))
					wrong++;
		}

		Console.WriteLine((wrong == 0 ? "WEAK_PASS: " : "WEAK_FAIL: " + wrong + " wrong of ") + weak.Count + " weak references");
		return wrong == 0 ? 0 : 1;
	}
}
