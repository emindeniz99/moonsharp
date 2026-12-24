// The part of Unity's baselib that libil2cpp links to, for Linux. The editor carries baselib for x64 only, as a
// library without its source, so build.py compiles this for ARM64. Written from the comments in baselib's headers.
#include "Baselib.h"
#include "C/Baselib_DynamicLibrary.h"
#include "C/Baselib_ErrorState.h"
#include "C/Baselib_SystemFutex.h"
#include "C/Baselib_Thread.h"
#include "C/Baselib_Timer.h"

#include <dlfcn.h>
#include <limits.h>
#include <linux/futex.h>
#include <sched.h>
#include <stdio.h>
#include <sys/syscall.h>
#include <time.h>
#include <unistd.h>

BASELIB_C_INTERFACE
{
    void Baselib_SystemFutex_Wait(int32_t* address, int32_t expected, uint32_t timeoutInMilliseconds)
    {
        timespec timeout = { (time_t)(timeoutInMilliseconds / 1000), (long)(timeoutInMilliseconds % 1000) * 1000000 };
        syscall(SYS_futex, address, FUTEX_WAIT_PRIVATE, expected, timeoutInMilliseconds == UINT32_MAX ? NULL : &timeout, NULL, 0);
    }

    void Baselib_SystemFutex_Notify(int32_t* address, uint32_t count, Baselib_WakeupFallbackStrategy)
    {
        syscall(SYS_futex, address, FUTEX_WAKE_PRIVATE, count > INT_MAX ? INT_MAX : (int)count, NULL, NULL, 0);
    }

    Baselib_Thread_Id Baselib_Thread_GetCurrentThreadId(void)
    {
        static thread_local const Baselib_Thread_Id id = (Baselib_Thread_Id)syscall(SYS_gettid);
        return id;
    }

    void Baselib_Thread_YieldExecution(void)
    {
        sched_yield();
    }

    // A tick is a nanosecond.
    const double Baselib_Timer_TickToNanosecondsConversionFactor = 1;

    Baselib_Timer_Ticks Baselib_Timer_GetHighPrecisionTimerTicks(void)
    {
        timespec now;
        clock_gettime(CLOCK_MONOTONIC, &now);
        return (Baselib_Timer_Ticks)now.tv_sec * 1000000000 + now.tv_nsec;
    }

    static Baselib_DynamicLibrary_Handle Opened(void* library, Baselib_ErrorState* errorState)
    {
        if (library != NULL)
            return Baselib_DynamicLibrary_Handle { (intptr_t)library };
        errorState->code = Baselib_ErrorCode_FailedToOpenDynamicLibrary;
        return Baselib_DynamicLibrary_Handle_Invalid;
    }

    Baselib_DynamicLibrary_Handle Baselib_DynamicLibrary_OpenUtf8(const char* pathnameUtf8, Baselib_ErrorState* errorState)
    {
        return Opened(pathnameUtf8 != NULL ? dlopen(pathnameUtf8, RTLD_NOW) : NULL, errorState);
    }

    Baselib_DynamicLibrary_Handle Baselib_DynamicLibrary_OpenProgramHandle(Baselib_ErrorState* errorState)
    {
        return Opened(dlopen(NULL, RTLD_NOW), errorState);
    }

    void* Baselib_DynamicLibrary_GetFunction(Baselib_DynamicLibrary_Handle handle, const char* functionName, Baselib_ErrorState* errorState)
    {
        void* function = dlsym((void*)handle.handle, functionName);
        if (function == NULL)
            errorState->code = Baselib_ErrorCode_FunctionNotFound;
        return function;
    }

    void Baselib_DynamicLibrary_Close(Baselib_DynamicLibrary_Handle handle)
    {
        if (handle.handle != Baselib_DynamicLibrary_Handle_Invalid.handle)
            dlclose((void*)handle.handle);
    }

    uint32_t Baselib_ErrorState_Explain(const Baselib_ErrorState* errorState, char buffer[], uint32_t bufferLen, Baselib_ErrorState_ExplainVerbosity)
    {
        return (uint32_t)snprintf(buffer, buffer != NULL ? bufferLen : 0, "baselib error %u", (unsigned)errorState->code) + 1;
    }
}
