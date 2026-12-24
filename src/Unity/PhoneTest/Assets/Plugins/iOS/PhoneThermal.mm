// The phone test's thermal state and Low Power Mode (PhoneTest.cs).
#import <Foundation/Foundation.h>

extern "C" int moonsharpPhoneThermal(void)
{
    return (int)NSProcessInfo.processInfo.thermalState;
}

extern "C" int moonsharpPhoneLowPower(void)
{
    return NSProcessInfo.processInfo.lowPowerModeEnabled ? 1 : 0;
}
