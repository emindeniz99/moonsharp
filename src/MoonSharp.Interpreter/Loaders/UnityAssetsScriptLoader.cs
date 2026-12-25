using System;
using System.Collections.Generic;
using System.Reflection;
using MoonSharp.Interpreter.Compatibility;

namespace MoonSharp.Interpreter.Loaders
{
	/// <summary>
	/// A script loader which can load scripts from assets in Unity3D.
	/// Scripts should be saved as .lua files (imported by the Unity package) or .txt files in a
	/// subdirectory of Assets/Resources.
	///
	/// When MoonSharp is activated on Unity3D and the default script loader is used,
	/// scripts should be saved in Assets/Resources/MoonSharp/Scripts.
	///
	/// "require" finds the scripts by name, without setup: ModulePaths starts as "?.lua", then "?".
	/// </summary>
	public class UnityAssetsScriptLoader : ScriptLoaderBase
	{
		Dictionary<string, string> m_Resources = new Dictionary<string, string>();

		/// <summary>
		/// The default path where scripts are meant to be stored (if not changed)
		/// </summary>
		public const string DEFAULT_PATH = "MoonSharp/Scripts";

		/// <summary>
		/// Initializes a new instance of the <see cref="UnityAssetsScriptLoader"/> class.
		/// </summary>
		/// <param name="assetsPath">The path, relative to Assets/Resources. For example
		/// if your scripts are stored under Assets/Resources/Scripts, you should
		/// pass the value "Scripts". If null, "MoonSharp/Scripts" is used. </param>
		public UnityAssetsScriptLoader(string assetsPath = null)
		{
			ModulePaths = UnpackStringPaths("?.lua;?");
			assetsPath = assetsPath ?? DEFAULT_PATH;
#if UNITY_5_3_OR_NEWER
            m_AssetsPath = assetsPath;
            LoadResourcesUnityNative(assetsPath);
#else
			LoadResourcesWithReflection(assetsPath);
#endif
		}


		/// <summary>
		/// Initializes a new instance of the <see cref="UnityAssetsScriptLoader"/> class.
		/// </summary>
		/// <param name="scriptToCodeMap">A dictionary mapping filenames to the proper Lua script code.</param>
		public UnityAssetsScriptLoader(Dictionary<string, string> scriptToCodeMap)
		{
			ModulePaths = UnpackStringPaths("?.lua;?");
			m_Resources = scriptToCodeMap;
		}

#if UNITY_5_3_OR_NEWER
        // A loader in a static field, such as the one of Script.DefaultOptions, lives on when play mode
        // starts without a reset of static fields: always in Unity 7, and before it with Domain Reload
        // turned off. It would keep the text of scripts that changed since. So a loader that read
        // Resources reads them again the first time it is used in a later play session.
        static int s_PlaySession;
        int m_PlaySession = s_PlaySession;
        string m_AssetsPath;

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void PlaySessionStarts()
        {
            s_PlaySession++;
        }

        /// <summary>
        /// The scripts under Resources have changed: every loader reads them again before it gives the next one. The editor code of
        /// the package calls it when a script is saved in Play mode.
        /// </summary>
        public static void ReadAgain()
        {
            s_PlaySession++;
        }

        void ReadAgainInANewPlaySession()
        {
            if (m_PlaySession != s_PlaySession && m_AssetsPath != null)
            {
                m_PlaySession = s_PlaySession;
                m_Resources = new Dictionary<string, string>();
                LoadResourcesUnityNative(m_AssetsPath);
            }
        }

        void LoadResourcesUnityNative(string assetsPath)
        {
            try
            {
                UnityEngine.Object[] array = UnityEngine.Resources.LoadAll(assetsPath, typeof(UnityEngine.TextAsset));

                for (int i = 0; i < array.Length; i++)
                {
                    UnityEngine.TextAsset o = (UnityEngine.TextAsset)array[i];

                    string name = o.name;
                    string text = o.text;

                    m_Resources[name] = text;
                }
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogErrorFormat("Error initializing UnityScriptLoader : {0}", ex);
            }
        }

#else

		void LoadResourcesWithReflection(string assetsPath)
		{
			try
			{
				Type resourcesType = Type.GetType("UnityEngine.Resources, UnityEngine");
				Type textAssetType = Type.GetType("UnityEngine.TextAsset, UnityEngine");

				MethodInfo textAssetNameGet = Framework.Do.GetGetMethod(Framework.Do.GetProperty(textAssetType, "name"));
				MethodInfo textAssetTextGet = Framework.Do.GetGetMethod(Framework.Do.GetProperty(textAssetType, "text"));

				MethodInfo loadAll = Framework.Do.GetMethod(resourcesType, "LoadAll",
					new Type[] { typeof(string), typeof(Type) });

				Array array = (Array)loadAll.Invoke(null, new object[] { assetsPath, textAssetType });

				for (int i = 0; i < array.Length; i++)
				{
					object o = array.GetValue(i);

					string name = textAssetNameGet.Invoke(o, null) as string;
					string text = textAssetTextGet.Invoke(o, null) as string;

					m_Resources[name] = text;
				}
			}
			catch (Exception ex)
			{
				Console.WriteLine("Error initializing UnityScriptLoader : {0}", ex);
				System.Diagnostics.Debug.WriteLine(string.Format("Error initializing UnityScriptLoader : {0}", ex));
			}
		}
#endif

		private string GetFileName(string filename)
		{
			int b = Math.Max(filename.LastIndexOf('\\'), filename.LastIndexOf('/'));

			if (b > 0)
				filename = filename.Substring(b + 1);

			// Unity names an asset after its file without the last extension: util.lua.txt is "util.lua",
			// an imported util.lua is "util".
			if (!m_Resources.ContainsKey(filename) && filename.EndsWith(".lua", StringComparison.Ordinal))
			{
				string name = filename.Substring(0, filename.Length - 4);

				if (m_Resources.ContainsKey(name))
					return name;
			}

			return filename;
		}

		/// <summary>
		/// Opens a file for reading the script code.
		/// It can return either a string, a byte[] or a Stream.
		/// If a byte[] is returned, the content is assumed to be a serialized (dumped) bytecode. If it's a string, it's
		/// assumed to be either a script or the output of a string.dump call. If a Stream, autodetection takes place.
		/// </summary>
		/// <param name="file">The file.</param>
		/// <param name="globalContext">The global context.</param>
		/// <returns>
		/// A string, a byte[] or a Stream.
		/// </returns>
		/// <exception cref="System.Exception">UnityAssetsScriptLoader.LoadFile : Cannot load  + file</exception>
		public override object LoadFile(string file, Table globalContext)
		{
#if UNITY_5_3_OR_NEWER
			ReadAgainInANewPlaySession();
#endif
			file = GetFileName(file);

			if (m_Resources.ContainsKey(file))
				return m_Resources[file];
			else
			{
				var error = string.Format(
@"Cannot load script '{0}'. By default, scripts should be .lua or .txt files placed under a Assets/Resources/{1} directory.
If you want scripts to be put in another directory or another way, use a custom instance of UnityAssetsScriptLoader or implement
your own IScriptLoader (possibly extending ScriptLoaderBase).", file, DEFAULT_PATH);

				throw new Exception(error);
			}
		}

		/// <summary>
		/// Checks if a given file exists
		/// </summary>
		/// <param name="file">The file.</param>
		/// <returns></returns>
		public override bool ScriptFileExists(string file)
		{
#if UNITY_5_3_OR_NEWER
			ReadAgainInANewPlaySession();
#endif
			file = GetFileName(file);
			return m_Resources.ContainsKey(file);
		}


		/// <summary>
		/// Gets the list of loaded scripts filenames (useful for debugging purposes).
		/// </summary>
		/// <returns></returns>
		public string[] GetLoadedScripts()
		{
#if UNITY_5_3_OR_NEWER
			ReadAgainInANewPlaySession();
#endif
			return new List<string>(m_Resources.Keys).ToArray();
		}



	}
}

