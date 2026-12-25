// Finds casts of a floating point number to an integer that cannot hold it, in the C++ code that il2cpp made. .NET gives some number for one; C++ leaves it open, x64 cuts the
// number or gives the smallest one, ARM64 the nearest that fits, and clang can take the result for anything. So a wrong one shows on a phone and not on a PC. CAST_CHECK=1 makes
// build.py ask clang for a call here with each such cast. At its end the program adds a line for each place to the file CAST_LOG: how often, the first number, the types and the address, which
// `llvm-symbolizer --obj=OUT/app ADDRESS` turns into the method.
#include <atomic>
#include <cstdint>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <unistd.h>

extern "C" const char __ehdr_start[];

namespace
{
struct Type { uint16_t kind, info; char name[1]; };
struct Data { const char* file; uint32_t line, column; const Type* from; const Type* to; };
struct Place { std::atomic<uintptr_t> at; std::atomic<uint64_t> count; double first; const Data* data; };
Place s_Places[4096];

struct Writer
{
	~Writer()
	{
		const char* name = getenv("CAST_LOG");
		FILE* f = name ? fopen(name, "a") : stderr;
		if (!f)
			return;
		for (Place& p : s_Places)
			if (p.count)
				fprintf(f, "%llu\t%.17g\t%s to %s\t0x%llx\n", (unsigned long long)p.count, p.first, p.data->from->name, p.data->to->name, (unsigned long long)(p.at - (uintptr_t)__ehdr_start - 1));
		if (name)
			fclose(f);
	}
} s_Writer;
}

extern "C" __attribute__((visibility("default"), noinline)) void __ubsan_handle_float_cast_overflow(Data* data, uintptr_t from)
{
	uintptr_t at = (uintptr_t)__builtin_return_address(0);
	double value = 0;
	if (data->from->info == 32) // the bits of a small number stand in the argument itself
	{
		float f;
		memcpy(&f, &from, 4);
		value = f;
	}
	else
		memcpy(&value, &from, 8);
	for (size_t k = at * 0x9E3779B97F4A7C15u >> 52;; k = (k + 1) & 4095)
	{
		uintptr_t old = s_Places[k].at.load();
		if (old == 0 && s_Places[k].at.compare_exchange_strong(old, at))
		{
			s_Places[k].first = value;
			s_Places[k].data = data;
			old = at;
		}
		if (old == at)
		{
			s_Places[k].count++;
			return;
		}
	}
}
