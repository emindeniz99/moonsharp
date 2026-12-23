using System;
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
		public DynValue lines(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return LinesIterator(args, 0, false);
		}

		/// <summary>
		/// The iterator of file:lines and io.lines, as Lua 5.2's io_readline: each call reads with the formats
		/// in <paramref name="args"/> from <paramref name="firstFormat"/> on (a line without any), and returns
		/// nothing at the end of the file, closing it if <paramref name="closeAtEnd"/>. It reads as it goes, so
		/// a file that does not end (or a "*a" format, which never returns nil) does not fill the memory.
		/// </summary>
		internal DynValue LinesIterator(CallbackArguments args, int firstFormat, bool closeAtEnd)
		{
			var formats = new List<DynValue>();

			for (int i = firstFormat; i < args.Count; i++)
				formats.Add(args[i]);

			return CallbackFunction.NewInternal((ctx, a) =>
			{
				if (!isopen())
					throw new ScriptRuntimeException("file is already closed");

				DynValue r = read(ctx, new CallbackArguments(formats, false));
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
							return DynValue.Nil;

						double howmany = args[i].Number;

						// Lua 5.2 reads up to (size_t)n characters: a negative count reads the rest of the file.
						string str = howmany >= 0 && howmany <= int.MaxValue ? ReadBuffer((int)howmany) : ReadToEnd();
						v = DynValue.NewString(str);
					}
					else 
					{
						string opt = args.AsType(i, "read", DataType.String, false).String;

						if (Eof())
						{
							v = opt.StartsWith("*a") ? DynValue.NewString("") : DynValue.Nil;
						}
						else if (opt.StartsWith("*n"))
						{
							double? d = ReadNumber();

							if (d.HasValue)
								v = DynValue.NewNumber(d.Value);
							else
								v = DynValue.Nil;
						}
						else if (opt.StartsWith("*a"))
						{
							string str = ReadToEnd();
							v = DynValue.NewString(str);
						}
						else if (opt.StartsWith("*l"))
						{
							string str = ReadLine();
							str = str.TrimEnd('\n', '\r');
							v = DynValue.NewString(str);
						}
						else if (opt.StartsWith("*L"))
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
				}

				return DynValue.NewTuple(rets.ToArray());
			}
		}


		public DynValue write(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			if (isopen() && !CanWrite)
				return BadFileDescriptor();

			try
			{
				for (int i = 0; i < args.Count; i++)
				{
					//string str = args.AsStringUsingMeta(executionContext, i, "file:write");
					string str = args.AsType(i, "write", DataType.String, false).String;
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

		public DynValue close(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			try
			{
				string msg = Close();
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


		/// <summary>
		/// Reads a number as Lua 5.2 does, with C's scanf("%lf"): the characters that can still become a numeral,
		/// one after the other. What it has read stays read when they do not make one ("-x" leaves "x").
		/// </summary>
		double? ReadNumber()
		{
			while (!Eof() && BasicModule.IsLuaSpace(Peek()))
				ReadBuffer(1);

			var text = new StringBuilder();
			Accept("+-", text);

			if (Accept("nN", text))
				return ReadWord("an") ? double.NaN : (double?)null;

			if (Accept("iI", text))
			{
				if (!ReadWord("nf") || (Accept("iI", text) && !ReadWord("nity")))
					return null;

				return text[0] == '-' ? double.NegativeInfinity : double.PositiveInfinity;
			}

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

			double d;
			return BasicModule.TryParseLuaNumber(text.ToString(0, length), out d) ? d : (double?)null;
		}

		/// <summary>Moves the next character to <paramref name="text"/> if it is one of these.</summary>
		bool Accept(string chars, StringBuilder text)
		{
			if (Eof() || chars.IndexOf(Peek()) < 0)
				return false;

			text.Append(ReadBuffer(1));
			return true;
		}

		/// <summary>Reads the rest of "nan" or "infinity", in any case. As in glibc, a wrong letter stays read.</summary>
		bool ReadWord(string letters)
		{
			foreach (char letter in letters)
			{
				if (Eof() || (ReadBuffer(1)[0] | 0x20) != letter)
					return false;
			}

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

		public abstract bool flush();
		public abstract DynValue seek(string whence, long offset = 0);
		public abstract bool setvbuf(string mode);

		public override string ToString()
		{
			if (isopen())
				return string.Format("file ({0:X8})", base.ReferenceID);
			else
				return "file (closed)";
		}
	}
}
