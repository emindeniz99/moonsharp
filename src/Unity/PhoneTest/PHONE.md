# The phone test

On a Mac, in this repository. You need Unity 2021.3 or newer (best 6000.3) from
Unity Hub with the iOS and Android modules (with SDK, NDK and OpenJDK), Xcode
with your Apple ID (Settings, Accounts; a free one works), and the .NET SDK
(`mise install dotnet`). Anything missing ends a command with `PROBLEM:` and what
to do; do that and run the command again.

1. **Prepare**, once: makes two Unity projects in `../moonsharp-phone`.

   ```sh
   python3 src/Unity/PhoneTest/phone.py prepare
   ```

   It works when it ends with `PREPARED: ...`. For one platform only, add
   `--only ios` or `--only android`.

2. **Phones**: connect them by cable and unlock them. iPhone: tap Trust, and
   turn on Settings, Privacy & Security, Developer Mode. Android: turn on USB
   debugging in Developer options and tap Allow. No Low Power Mode or battery
   saver.

3. **iPhone**:

   ```sh
   python3 src/Unity/PhoneTest/phone.py ios
   ```

4. **Android**:

   ```sh
   python3 src/Unity/PhoneTest/phone.py android
   ```

   Steps 3 and 4 build, install and start two apps, `MoonSharp High` and
   `MoonSharp Medium` (the stripping levels), one after the other. Leave the
   phone unlocked. `ACTION NEEDED:` says when you have to tap something; the
   command goes on by itself. On the phone, each check is a line, PASS or FAIL,
   with a large PASS or FAIL on top at the end. It works when the command prints,
   for each app:

   ```text
   MOONSHARP_PHONE_RESULT PASS 28 passed, 0 failed, stripping High, <phone>, build <id>
   ```

5. **Send** the four files that the commands name at the end (in
   `../moonsharp-phone/results`), or a photo of each app's last screen. On the
   phone, **Copy the result** copies the same text.

A check that ends the app counts as FAIL: the app starts again, leaves that
check out and runs the others. The BENCH lines are the time of one call from Lua
to C#, or of one round of a game program: the median, then the lowest and
highest of 7 runs. To print the commands without running them, add `--dry-run`.
To clean up, delete the two apps and `../moonsharp-phone`.
