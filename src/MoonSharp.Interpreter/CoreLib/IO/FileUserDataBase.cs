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
		// It has to be open, whatever else is wrong with the arguments.
		FileUserDataBase TakeFile(ref CallbackArguments args)
		{
			FileUserDataBase file = null;

			if (!args.SkippedSelf && args.Count > 0 && args[0].Type == DataType.UserData)
				file = args[0].UserData.Object as FileUserDataBase;

			if (file != null)
				args = new CallbackArguments(args.GetArray(1), false);

			return (file ?? this).CheckIsOpen();
		}

		internal FileUserDataBase CheckIsOpen()
		{
			if (!isopen())
				throw new ScriptRuntimeException("attempt to use a closed file");

			return this;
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

				// nil and a message: the file cannot be read.
				if (r.Type == DataType.Tuple && r.Tuple.Length > 1)
					throw new ScriptRuntimeException(r.Tuple[1].String);

				if (closeAtEnd)
					Close();

				return DynValue.Void;
			}, "lines");
		}

		static string WithoutLineEnd(string line)
		{
			return line.EndsWith("\n", StringComparison.Ordinal) ? line.Substring(0, line.Length - 1) : line;
		}

		// What C's stdio gives for a read from a file opened only for writing, or the reverse: EBADF.
		static DynValue BadFileDescriptor()
		{
			return DynValue.NewTuple(DynValue.Nil, DynValue.NewString("Bad file descriptor"), DynValue.NewNumber(9));
		}

		// The device or the host's stream failed: a full disk, a lost network drive. Lua returns nil, the message
		// and a number.
		static bool IsDeviceError(Exception ex)
		{
			return !(ex is InterpreterException || ex is OutOfMemoryException);
		}

		static DynValue Failure(Exception ex)
		{
			return DynValue.NewTuple(DynValue.Nil, DynValue.NewString(IoModule.IoErrorText(ex)), DynValue.NewNumber(IoModule.IoErrorNumber(ex)));
		}

		public DynValue read(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return Lua55.Library55.Failure(executionContext, TakeFile(ref args).ReadFormats(args, executionContext.Lua55));
		}

		internal DynValue ReadFormats(CallbackArguments args, bool lua55)
		{
			try
			{
				return ReadAll(args, lua55);
			}
			catch (Exception ex) when (IsDeviceError(ex))
			{
				return Failure(ex);
			}
		}

		DynValue ReadAll(CallbackArguments args, bool lua55)
		{
			// The reader of a write-only file is null: a NullReferenceException ended the host.
			if (isopen() && !CanRead)
				return BadFileDescriptor();

			if (args.Count == 0)
			{
				string str = ReadLine();

				if (str == null)
					return DynValue.Nil;

				return DynValue.NewString(WithoutLineEnd(str));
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
						string opt = args[i].Type == DataType.String ? args[i].String : "";

						// Lua 5.3 dropped the '*' of a format and still takes it.
						if (lua55 && opt.Length > 0 && opt[0] != '*')
							opt = "*" + opt;

						char format = opt.Length > 1 ? opt[1] : '\0';

						if (opt.Length == 0 || opt[0] != '*')
							throw ScriptRuntimeException.BadArgument(i, "read", "invalid option");

						if ("nalL".IndexOf(format) < 0)
							throw ScriptRuntimeException.BadArgument(i, "read", "invalid format");

						if (Eof())
						{
							v = format == 'a' ? DynValue.NewString("") : DynValue.Nil;
						}
						else if (format == 'n')
						{
							v = ReadNumber(lua55);
						}
						else if (format == 'a')
						{
							string str = ReadToEnd();
							v = DynValue.NewString(str);
						}
						else if (format == 'l')
						{
							v = DynValue.NewString(WithoutLineEnd(ReadLine()));
						}
						else
						{
							v = DynValue.NewString(ReadLine());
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
			return Lua55.Library55.Failure(executionContext, TakeFile(ref args).WriteAll(args, executionContext.Lua55));
		}

		internal DynValue WriteAll(CallbackArguments args, bool lua55)
		{
			// Without arguments nothing is written, so nothing fails.
			if (!CanWrite && args.Count > 0)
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

					// A Lua 5.2 script writes the low byte of such a character, as always.
					for (int k = 0; lua55 && IsBinary && k < str.Length; k++)
					{
						if (str[k] > 255)
							throw Lua55.StringLibrary55.NoByte(args.NumberInMessage(i), "write", k);
					}

					Write(str);
				}

				return UserData.Create(this);
			}
			catch (Exception ex) when (IsDeviceError(ex))
			{
				return Failure(ex);
			}
		}

		/// <summary>
		/// __close: a file is a to-be-closed value in Lua 5.5 ('local f &lt;close&gt; = io.open(name)', and the file
		/// that io.lines hands to its loop). A file that is closed already stays so.
		/// </summary>
		[MoonSharpUserDataMetamethod("__close")]
		public DynValue toclose(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			FileUserDataBase file = args.Count > 0 && args[0].Type == DataType.UserData ? args[0].UserData.Object as FileUserDataBase : null;
			file = file ?? this;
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
			catch (Exception ex) when (IsDeviceError(ex))
			{
				return Lua55.Library55.Failure(executionContext, Failure(ex));
			}
		}


		public DynValue flush(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return Lua55.Library55.Failure(executionContext, TakeFile(ref args).FlushAll());
		}

		internal DynValue FlushAll()
		{
			try
			{
				Flush();
				return DynValue.True;
			}
			catch (Exception ex) when (IsDeviceError(ex))
			{
				return Failure(ex);
			}
		}

		public DynValue seek(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			FileUserDataBase file = TakeFile(ref args);
			string whence = Option(args, "seek", "cur", "set", "cur", "end");
			DynValue voffset = args.AsType(1, "seek", DataType.Number, true);
			double offset = voffset.IsNil() ? 0 : voffset.Number;

			if (!(offset >= long.MinValue && offset < -(double)long.MinValue && Math.Floor(offset) == offset))
				throw ScriptRuntimeException.BadArgument(1, "seek", "not an integer in proper range");

			DynValue flushed = file.FlushAll();

			try
			{
				DynValue position = flushed.Type == DataType.Tuple ? flushed : file.Seek(whence, (long)offset);

				// The position is an integer since Lua 5.3.
				if (position.Type == DataType.Number && executionContext.Lua55)
					return DynValue.NewInteger((long)position.Number);

				return Lua55.Library55.Failure(executionContext, position);
			}
			catch (Exception ex) when (IsDeviceError(ex))
			{
				return Lua55.Library55.Failure(executionContext, Failure(ex));
			}
		}

		// luaL_checkoption for the first argument, which only an optional one may leave out.
		static string Option(CallbackArguments args, string funcName, string defaultValue, params string[] options)
		{
			DynValue v = args.AsType(0, funcName, DataType.String, defaultValue != null);
			string option = v.IsNil() ? defaultValue : v.String;

			if (Array.IndexOf(options, option) < 0)
				throw ScriptRuntimeException.BadArgument(0, funcName, "invalid option '" + option + "'");

			return option;
		}

		public DynValue setvbuf(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			FileUserDataBase file = TakeFile(ref args);
			string mode = Option(args, "setvbuf", null, "no", "full", "line");
			args.AsType(1, "setvbuf", DataType.Number, true); // the size: a .NET stream gets its own when it opens
			DynValue flushed = file.FlushAll();

			try
			{
				if (flushed.Type != DataType.Tuple)
					file.SetBuffering(mode);

				return Lua55.Library55.Failure(executionContext, flushed);
			}
			catch (Exception ex) when (IsDeviceError(ex))
			{
				return Lua55.Library55.Failure(executionContext, Failure(ex));
			}
		}

		/// <summary>
		/// Reads a number as Lua 5.2 does, with C's scanf("%lf"): the characters that can still become a numeral,
		/// one after the other. What it has read stays read when they do not make one ("-x" leaves "x").
		/// Unlike scanf it does not read "inf" and "nan": tonumber and later Lua versions refuse them, and it would
		/// take the first letters of other words.
		/// </summary>
		// The longest numeral that Lua reads since 5.3 (L_MAXLENNUM in liolib.c).
		const int MaxNumeral = 200;
		int m_NumeralLimit;

		DynValue ReadNumber(bool lua55)
		{
			while (!Eof() && BasicModule.IsLuaSpace(Peek()))
				ReadBuffer(1);

			m_NumeralLimit = lua55 ? MaxNumeral : int.MaxValue;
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
				return m_NumeralLimit > 0 && LuaInteger.TryParseNumber(text.ToString(), out number) ? number.ToDynValue() : DynValue.Nil;
			}

			double d;
			return BasicModule.TryParseLuaNumber(text.ToString(0, length), out d) ? DynValue.NewNumber(d) : DynValue.Nil;
		}

		/// <summary>Moves the next character to <paramref name="text"/> if it is one of these.</summary>
		bool Accept(string chars, StringBuilder text)
		{
			if (Eof() || chars.IndexOf(Peek()) < 0)
				return false;

			// One character too many: the rest stays in the file, and the result is nil.
			if (text.Length >= m_NumeralLimit)
			{
				m_NumeralLimit = 0;
				return false;
			}

			text.Append(ReadBuffer(1));
			return true;
		}

		protected abstract bool Eof();
		// With its line end, if it has one. null at the end of the file.
		protected abstract string ReadLine();
		protected abstract string ReadBuffer(int p);
		protected abstract string ReadToEnd();
		protected abstract char Peek();
		protected abstract void Write(string value);


		protected internal abstract bool isopen();
		protected abstract bool CanRead { get; }
		protected abstract bool CanWrite { get; }
		protected virtual bool IsBinary { get { return false; } }
		protected abstract string Close();

		protected internal abstract void Flush();
		protected abstract DynValue Seek(string whence, long offset);
		protected abstract void SetBuffering(string mode);

		public override string ToString()
		{
			if (isopen())
				return string.Format("file (0x{0:x8})", base.ReferenceID);
			else
				return "file (closed)";
		}
	}
}
