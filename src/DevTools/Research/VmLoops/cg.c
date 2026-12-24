// What count.sh and steps.sh call around the part they count. Under callgrind: its two requests. With STEPS set, cg_zero
// forks a child that single-steps this thread through ptrace until cg_dump and writes the address of every instruction and
// the stack pointer to $STEPS/<n>: slow (30 us an instruction), but it counts the machine code that really runs.
#define _GNU_SOURCE
#include <fcntl.h>
#include <sched.h>
#include <signal.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <sys/ptrace.h>
#include <sys/syscall.h>
#include <sys/user.h>
#include <sys/wait.h>
#include <unistd.h>
#include <valgrind/callgrind.h>

static uint64_t trace[1 << 16][2];
static int number;
static cpu_set_t cores;

__attribute__((noinline)) void cg_end(void) { __asm__ volatile(""); }

static void step(pid_t thread, int ready)
{
	char path[512]; int status, used = 0; struct user_regs_struct regs;
	snprintf(path, sizeof path, "%s/%d", getenv("STEPS"), number);
	int out = open(path, O_CREAT | O_TRUNC | O_WRONLY, 0644);
	if (ptrace(PTRACE_ATTACH, thread, 0, 0)) _exit(1);
	waitpid(thread, &status, __WALL);
	write(ready, "x", 1);
	for (long signal = 0;;) {
		if (ptrace(PTRACE_SINGLESTEP, thread, 0, signal)) _exit(2);
		if (waitpid(thread, &status, __WALL) < 0 || !WIFSTOPPED(status)) _exit(3);
		signal = WSTOPSIG(status) == SIGTRAP || WSTOPSIG(status) == SIGSTOP ? 0 : WSTOPSIG(status);
		ptrace(PTRACE_GETREGS, thread, 0, &regs);
		trace[used][0] = regs.rip;
		trace[used++][1] = regs.rsp;
		int done = regs.rip == (uint64_t)cg_end;
		if (used == 1 << 16 || done) { write(out, trace, used * sizeof trace[0]); used = 0; }
		if (done) break;
	}
	ptrace(PTRACE_DETACH, thread, 0, 0);
	snprintf(path, sizeof path, "cp /proc/%d/maps %s/maps", thread, getenv("STEPS"));
	execl("/bin/sh", "sh", "-c", path, (char *)0);
	_exit(4);
}

void cg_zero(void)
{
	CALLGRIND_ZERO_STATS;
	if (!getenv("STEPS")) return;
	int ready[2]; char c;
	pid_t thread = syscall(SYS_gettid);
	number++;
	pipe(ready);
	sched_getaffinity(0, sizeof cores, &cores); // both on one core: a step then takes half the time
	cpu_set_t one; CPU_ZERO(&one); CPU_SET(sched_getcpu(), &one);
	sched_setaffinity(0, sizeof one, &one);
	if (fork() == 0) step(thread, ready[1]);
	close(ready[1]);
	read(ready[0], &c, 1);
	close(ready[0]);
}

void cg_dump(const char *name)
{
	CALLGRIND_DUMP_STATS_AT(name);
	if (!getenv("STEPS")) return;
	char path[512]; int status;
	cg_end();
	wait(&status);
	sched_setaffinity(0, sizeof cores, &cores);
	snprintf(path, sizeof path, "%s/labels", getenv("STEPS"));
	FILE *f = fopen(path, "a"); fprintf(f, "%d %s %d\n", number, name, WEXITSTATUS(status)); fclose(f);
}
