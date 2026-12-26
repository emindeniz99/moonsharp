# Dates and times in a game

`Date` knows a moment and one offset from UTC. It does not know when a day begins for a player in Paris, what a month later is, or that some days have 23 hours. `Temporal` does. It is a part of the language that a game
[adds](#add-it), and it is the same in Chrome, Firefox and Node 26, so a server can run the same file.

| What you have | The type |
|---|---|
| a moment, the same for all players: when a building is ready, when the server answered | `Temporal.Instant` |
| a day in a calendar: a birthday, the day of the last reward | `Temporal.PlainDate` |
| a day and a time in a place: midnight for this player | `Temporal.ZonedDateTime` |
| how long something takes | `Temporal.Duration` |

## A daily reward that comes back at midnight

At midnight where the player lives, also on the night when the clock is changed:

```js
// lastClaim: "2026-12-24" from the saved game, or nothing the first time.
function dailyReward(lastClaim, now = Temporal.Now.zonedDateTimeISO()) {
	const today = now.toPlainDate();
	const tomorrow = now.startOfDay().add({ days: 1 });
	return {
		canClaim: !lastClaim || Temporal.PlainDate.compare(lastClaim, today) < 0,
		isStreak: !!lastClaim && today.subtract({ days: 1 }).equals(lastClaim),
		secondsLeft: Math.ceil(now.until(tomorrow).total("seconds")),
		today: today.toString(), // save this when the player takes the reward
	};
}
```

## A season that ends on a date

At the same moment for everybody, so the end has a zone of its own and the player's does not matter:

```js
const seasonEnd = Temporal.Instant.from("2027-03-01T00:00Z");

function seasonText(now = Temporal.Now.instant()) {
	if (Temporal.Instant.compare(now, seasonEnd) >= 0) return "The season is over";
	const left = now.until(seasonEnd).round({ largestUnit: "days", smallestUnit: "minutes", roundingMode: "ceil" });
	return left.days > 0 ? `${left.days} days ${left.hours} hours` : `${left.hours} hours ${left.minutes} minutes`;
}
```

If it ends at midnight for each player, write `Temporal.PlainDate.from("2027-03-01").toZonedDateTime(Temporal.Now.timeZoneId()).toInstant()`.

## A cooldown that goes on while the game is closed

```js
function startBuilding(hours, now = Temporal.Now.instant()) {
	return now.add({ hours }).toString(); // "2026-12-24T20:30:00Z" for the saved game
}

function secondsUntil(ready, now = Temporal.Now.instant()) {
	return Math.max(0, Math.ceil(now.until(ready).total("seconds")));
}
```

## Three things to know

- **A player can change the clock of the phone.** Where that would be worth something, take `now` from your server: all functions above have it as an argument, and `Temporal.Instant.from(text)` reads what a server sends.
- **Save texts, not numbers.** `toString()` gives one, and `from` reads it in any language and on any server.
- **Each result is a new object,** of about 200 bytes. For a text that counts down in every frame, ask once and keep a number: `const readyAt = Temporal.Instant.from(ready).epochMilliseconds`, and then `readyAt - Date.now()`.

## Add it

**1.** In Unity: *Project Settings > JavaScript Engine*, the tick *Temporal*. On .NET: a reference to `JsEngine.Temporal`.

**2.** With the tick alone all scripts have `Temporal` with UTC and offsets such as `+03:00`. For the time zones of the world, before the first script:

```csharp
JsGame.Options.Libraries.Add(JsTemporal.With(JsZones.Read(zones.text), PlayerZone.Name)); // zones is a TextAsset, the file zones.txt
```

You write `zones.txt` once, with [a tool](../Zones/README.md#zonestxt) of the repository, `Modules/Zones/Tool/zones.sh 2000`: 36 KB with all zones and their changes since 2000, 9 to download. Before 2000 a zone keeps its offset of 2000-01-01, so noon in July 1995 can be an hour off; a `PlainDate`
has no zone and is always right. Do not take `JsZones.OfSystem` in Unity: it asks the device, and on a Mac that did not know `Europe/Istanbul`. It is for servers.

An engine of your own takes the same, or `JsTemporal.Library` without zones, in `new EngineOptions { Libraries = { .. } }`.

**3.** The player's zone, for `Temporal.Now`. .NET on a server gives it as `TimeZoneInfo.Local.Id`. Unity has no name for it that is the same everywhere, so a phone is asked (written from the documentation of both, and not tried on a phone yet):

```csharp
static class PlayerZone
{
#if UNITY_IOS && !UNITY_EDITOR
	[System.Runtime.InteropServices.DllImport("__Internal")] static extern string PlayerZoneName(); // Assets/Plugins/iOS/PlayerZone.mm, below
	public static string Name { get { return PlayerZoneName(); } }
#elif UNITY_ANDROID && !UNITY_EDITOR
	public static string Name
	{
		get
		{
			using (var zones = new UnityEngine.AndroidJavaClass("java.util.TimeZone"))
			using (var zone = zones.CallStatic<UnityEngine.AndroidJavaObject>("getDefault"))
				return zone.Call<string>("getID");
		}
	}
#else
	public static string Name { get { return "UTC"; } }
#endif
}
```

```objc
#import <Foundation/Foundation.h>
extern "C" char* PlayerZoneName() { return strdup([NSTimeZone localTimeZone].name.UTF8String); }
```

A name that `zones.txt` does not know is an `ArgumentException`, for example when the phone has a newer list than the game. Then use the offset of today, which only is wrong when the clock changes: without a name
`Temporal.Now` has the offset `EngineOptions.TimeZoneMinutes`, and `(int)System.TimeZoneInfo.Local.GetUtcOffset(System.DateTime.UtcNow).TotalMinutes` is one.

**What it costs:** about 110 KB more to download ([measured](../README.md#what-it-costs)), nothing for a game without the tick. The zones are [a file of their own](../Zones/README.md).

**What it does not have:** `toLocaleString` gives the text of `toString`, since the names of months in each language are the module `Intl`. Beside the usual calendar there are `gregory`, `buddhist`, `japanese` and `roc`.
