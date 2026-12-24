using System;
using MoonSharp.Interpreter.Execution.VM;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace MoonSharp.Interpreter.CoreLib.IO
{
	/// <summary>
	/// Abstract class implementing a file Lua userdata. Methods are meant to be called by Lua code.
	/// </summary>
	internal abstract class FileUserDataBase : RefIdObject
	{
		// f.read(f, ...) is f:read(...) in Lua, whose functions take the file as their first argument. Here f.read
		// knows its f, so a file in front of the arguments of a call without ':' is that argument.
		FileUserDataBase TakeFile(ref CallbackArguments args)
		{
			if (args.SkippedSelf || args.Count == 0 || args[0].Type != DataType.UserData)
				return this;

			FileUserDataBase file = args[0].UserData.Object as FileUserDataBase;

			if (file != null)
				args = new CallbackArguments(args.GetArray(1), false);

			return file ?? this;
		}

		public DynValue lines(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return TakeFile(ref args).LinesIterator(args, 0, false, executionContext.Lua55);
		}

		/// <summary>
		/// The iterator of file:lines and io.lines, as Lua 5.2's io_readline: each call reads with the formats
		/// in <paramref name="args"/> from <paramref name="firstFormat"/> on (a line without any), and returns
		/// nothing at the end of the file, closing it if <paramref name="closeAtEnd"/>. It reads as it goes, so
		/// a file that does not end (or a "*a" format, which never returns nil) does not fill the memory.
		/// </summary>
		internal DynValue LinesIterator(CallbackArguments args, int firstFormat, bool closeAtEnd, bool lua55)
		{
			var formats = new List<DynValue>();

			for (int i = firstFormat; i < args.Count; i++)
				formats.Add(args[i]);

			return CallbackFunction.NewInternal((ctx, a) =>
			{
				if (!isopen())
					throw new ScriptRuntimeException("file is already closed");

				DynValue r = ReadFormats(new CallbackArguments(formats, false), lua55);
				DynValue first = r.Type == DataType.Tuple ? (r.Tuple.Length > 0 ? r.Tuple[0] : DynValue.Nil) : r;

				if (first.IsNotNil())
					return r;

				if (closeAtEnd)
					Close();

				return DynValue.Void;
			}, "lines");
		}

		// What C's stdio gives for a read from a file opened only for writing, or the reverse: EBADF.
		static DynValue BadFileDescriptor()
		{
			return DynValue.NewTuple(DynValue.Nil, DynValue.NewString("Bad file descriptor"), DynValue.NewNumber(9));
		}

		public DynValue read(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return TakeFile(ref args).ReadFormats(args, executionContext.Lua55);
		}

		internal DynValue ReadFormats(CallbackArguments args, bool lua55)
		{
			// The reader of a write-only file is null: a NullReferenceException ended the host.
			if (isopen() && !CanRead)
				return BadFileDescriptor();

			if (args.Count == 0)
			{
				string str = ReadLine();

				if (str == null)
					return DynValue.Nil;

				str = str.TrimEnd('\n', '\r');
				return DynValue.NewString(str);
			}
			else
			{
				List<DynValue> rets = new List<DynValue>();

				for (int i = 0; i < args.Count; i++)
				{
					DynValue v;

					if (args[i].Type == DataType.Number)
					{
						if (Eof())
						{
							v = DynValue.Nil;
						}
						else
						{
							double howmany = args[i].Number;

							if (lua55 && Math.Floor(howmany) != howmany)
								throw ScriptRuntimeException.BadArgument(i, "read", "number has no integer representation");

							// Lua 5.2 reads up to (size_t)n characters: a negative count reads the rest of the file.
							string str = howmany >= 0 && howmany <= int.MaxValue ? ReadBuffer((int)howmany) : ReadToEnd();
							v = DynValue.NewString(str);
						}
					}
					else 
					{
						string opt = args.AsType(i, "read", DataType.String, false).String;

						// Lua 5.3 dropped the '*' of a format and still takes it.
						if (!opt.StartsWith("*", StringComparison.Ordinal))
							opt = "*" + opt;

						if (Eof())
						{
							v = opt.StartsWith("*a", StringComparison.Ordinal) ? DynValue.NewString("") : DynValue.Nil;
						}
						else if (opt.StartsWith("*n", StringComparison.Ordinal))
						{
							v = ReadNumber(lua55);
						}
						else if (opt.StartsWith("*a", StringComparison.Ordinal))
						{
							string str = ReadToEnd();
							v = DynValue.NewString(str);
						}
						else if (opt.StartsWith("*l", StringComparison.Ordinal))
						{
							string str = ReadLine();
							str = str.TrimEnd('\n', '\r');
							v = DynValue.NewString(str);
						}
						else if (opt.StartsWith("*L", StringComparison.Ordinal))
						{
							string str = ReadLine();

							str = str.TrimEnd('\n', '\r');
							str += "\n";
							
							v = DynValue.NewString(str);
						}
						else
						{
							throw ScriptRuntimeException.BadArgument(i, "read", "invalid option");
						}
					}

					rets.Add(v);

					// As in Lua, a format that fails ends the read: its nil comes after the values before it.
					if (v.IsNil())
						break;
				}

				return DynValue.NewTuple(rets.ToArray());
			}
		}


		public DynValue write(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return TakeFile(ref args).WriteAll(args, executionContext.Lua55);
		}

		internal DynValue WriteAll(CallbackArguments args, bool lua55)
		{
			if (isopen() && !CanWrite)
				return BadFileDescriptor();

			try
			{
				for (int i = 0; i < args.Count; i++)
				{
					//string str = args.AsStringUsingMeta(executionContext, i, "file:write");
					string str;

					// A float as Lua 5.5 writes it: "1.0".
					if (lua55 && args.TypeAt(i) == DataType.Number && !args[i].IsInteger)
						str = NumberFormatting.ToLua55String(args[i].Number);
					else
						str = args.AsType(i, "write", DataType.String, false).String;
					Write(str);
				}

				return UserData.Create(this);
			}
			catch (ScriptRuntimeException)
			{
				throw;
			}
			catch (Exception ex)
			{
				return DynValue.NewTuple(DynValue.Nil, DynValue.NewString(ex.Message));
			}
		}

		/// <summary>
		/// __close: a file is a to-be-closed value in Lua 5.5 ('local f &lt;close&gt; = io.open(name)', and the file
		/// that io.lines hands to its loop). A file that is closed already stays so.
		/// </summary>
		[MoonSharpUserDataMetamethod("__close")]
		public DynValue toclose(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			FileUserDataBase file = TakeFile(ref args);
			return file.isopen() ? file.close(executionContext, new CallbackArguments(new DynValue[0], false)) : DynValue.Nil;
		}

		public DynValue close(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			try
			{
				string msg = TakeFile(ref args).Close();
				if (msg == null)
					return DynValue.True;
				else
					return DynValue.NewTuple(DynValue.Nil, DynValue.NewString(msg));
			}
			catch (ScriptRuntimeException)
			{
				throw;
			}
			catch (Exception ex)
			{
				return DynValue.NewTuple(DynValue.Nil, DynValue.NewString(ex.Message));
			}
		}


		public DynValue flush(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			TakeFile(ref args).Flush();
			return DynValue.True;
		}

		public DynValue seek(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			FileUserDataBase file = TakeFile(ref args);
			DynValue position = file.Seek(args[0].ToObject<string>(), args[1].IsNil() ? 0 : args[1].ToObject<long>());

			if (position.Type == DataType.Number && executionContext.Lua55)
				return DynValue.NewInteger((long)position.Number);

			return position;
		}

		public DynValue setvbuf(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			TakeFile(ref args).SetBuffering(args[0].ToObject<string>());
			return DynValue.True;
		}

		/// <summary>
		/// Reads a number as Lua 5.2 does, with C's scanf("%lf"): the characters that can still become a numeral,
		/// one after the other. What it has read stays read when they do not make one ("-x" leaves "x").
		/// Unlike scanf it does not read "inf" and "nan": tonumber and later Lua versions refuse them, and it would
		/// take the first letters of other words.
		/// </summary>
		DynValue ReadNumber(bool lua55)
		{
			while (!Eof() && BasicModule.IsLuaSpace(Peek()))
				ReadBuffer(1);

			var text = new StringBuilder();
			Accept("+-", text);

			bool hasDigits = Accept("0", text);
			bool hex = hasDigits && Accept("xX", text);
			string digits = hex ? "0123456789abcdefABCDEF" : "0123456789";

			if (hex)
				hasDigits = false;

			while (Accept(digits, text))
				hasDigits = true;

			if (Accept(".", text))
			{
				while (Accept(digits, text))
					hasDigits = true;
			}

			// An exponent without digits is read, but does not count: "1e+" is 1.
			int length = text.Length;

			if (hasDigits && Accept(hex ? "pP" : "eE", text))
			{
				Accept("+-", text);

				while (Accept("0123456789", text))
					length = text.Length;
			}

			// Lua 5.5 reads the whole numeral, and an integer where it is one.
			if (lua55)
			{
				LuaValue number;
				return LuaInteger.TryParseNumber(text.ToString(), out number) ? number.ToDynValue() : DynValue.Nil;
			}

			double d;
			return BasicModule.TryParseLuaNumber(text.ToString(0, length), out d) ? DynValue.NewNumber(d) : DynValue.Nil;
		}

		/// <summary>Moves the next character to <paramref name="text"/> if it is one of these.</summary>
		bool Accept(string chars, StringBuilder text)
		{
			if (Eof() || chars.IndexOf(Peek()) < 0)
				return false;

			text.Append(ReadBuffer(1));
			return true;
		}

		protected abstract bool Eof();
		protected abstract string ReadLine();
		protected abstract string ReadBuffer(int p);
		protected abstract string ReadToEnd();
		protected abstract char Peek();
		protected abstract void Write(string value);


		protected internal abstract bool isopen();
		protected abstract bool CanRead { get; }
		protected abstract bool CanWrite { get; }
		protected abstract string Close();

		protected internal abstract void Flush();
		protected abstract DynValue Seek(string whence, long offset);
		protected abstract void SetBuffering(string mode);

		public override string ToString()
		{
			if (isopen())
				return string.Format("file ({0:X8})", base.ReferenceID);
			else
				return "file (closed)";
		}
	}
}
