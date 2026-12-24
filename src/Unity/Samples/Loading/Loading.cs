using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MoonSharp.Interpreter;
using UnityEngine;

namespace MoonSharp.Samples
{
	/// <summary>
	/// Runs loading.lua, a script that waits for C#: it loads a text in the background, shows it and counts down.
	/// Add this to any object and press Play. The game is never held up: each wait ends the script's part of the
	/// frame, and the script goes on in the frame in which the work is done, on the main thread.
	/// </summary>
	public class Loading : MonoBehaviour
	{
		public TextAsset luaFile;

		readonly Loader loader = new Loader();
		readonly CancellationTokenSource destroyed = new CancellationTokenSource();

		// The script runs to its first wait here. The rest of it runs when the tasks complete.
		async void Start()
		{
			MoonSharp.Generated.GeneratedUserData.RegisterAll();

			var script = new Script();
			script.Globals["loader"] = loader;

			try
			{
				await script.DoStringAsync(luaFile.text, null, luaFile.name + ".lua", destroyed.Token);
			}
			catch (InterpreterException e)
			{
				Debug.LogError(e.DecoratedMessage ?? e.Message, this);
			}
			catch (OperationCanceledException)
			{
				// The object is gone, and the script with it.
			}
		}

		void Update()
		{
			loader.Frame(Time.deltaTime);
		}

		// A script that waits is not run again after this.
		void OnDestroy()
		{
			destroyed.Cancel();
		}

		void OnGUI()
		{
			GUILayout.Label(loader.Shown);
		}

#if UNITY_EDITOR
		// Unity calls this when you add the component.
		void Reset()
		{
			string path = UnityEditor.AssetDatabase.GetAssetPath(UnityEditor.MonoScript.FromMonoBehaviour(this));
			luaFile = UnityEditor.AssetDatabase.LoadAssetAtPath<TextAsset>(path.Replace("Loading.cs", "loading.lua"));
		}
#endif
	}

	/// <summary>
	/// What the script can do. A method that returns a task is a call like any other for the script, which goes on
	/// with the result when the task is done. A task that fails is an error at that line.
	/// </summary>
	[MoonSharpUserData]
	public class Loader
	{
		[MoonSharpHidden]
		public string Shown = "";

		public void Show(string text)
		{
			Shown = text;
		}

		// Unity loads the file of a Resources folder in the background and says when it has it.
		public Task<string> Text(string name)
		{
			var text = new TaskCompletionSource<string>();
			ResourceRequest request = Resources.LoadAsync<TextAsset>(name);

			request.completed += _ =>
			{
				var asset = request.asset as TextAsset;
				if (asset != null)
					text.SetResult(asset.text);
				else
					text.SetException(new ArgumentException("there is no text named " + name));
			};

			return text.Task;
		}

#if UNITY_2023_1_OR_NEWER
		// Unity's own Awaitable, and anything else with GetAwaiter, works as a task does.
		public Awaitable Wait(float seconds)
		{
			return Awaitable.WaitForSecondsAsync(seconds);
		}

		[MoonSharpHidden]
		public void Frame(float seconds)
		{
		}
#else
		readonly List<KeyValuePair<float, TaskCompletionSource<bool>>> waits = new List<KeyValuePair<float, TaskCompletionSource<bool>>>();
		float now;

		// Before Unity 2023.1 there is no Awaitable: a task that Update completes.
		public Task Wait(float seconds)
		{
			var wait = new TaskCompletionSource<bool>();
			waits.Add(new KeyValuePair<float, TaskCompletionSource<bool>>(now + seconds, wait));
			return wait.Task;
		}

		[MoonSharpHidden]
		public void Frame(float seconds)
		{
			now += seconds;

			for (int i = waits.Count - 1; i >= 0; i--)
			{
				if (waits[i].Key > now)
					continue;

				TaskCompletionSource<bool> wait = waits[i].Value;
				waits.RemoveAt(i);
				wait.SetResult(true); // the script goes on here, inside this call
			}
		}
#endif
	}
}
