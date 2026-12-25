# JavaScript Engine for Unity: Debugger

Stops the `.js` and `.ts` files of a Unity game at breakpoints: conditions, steps, pause, errors, variables, watches and the Debug Console.

1. Switch *Debugger* on at one *JavaScript* component, or call `engine.StartDebugger(4711)` before the first script is read.
2. Press Play. The Console says the port.
3. Open the folder of the project here, choose *Run > Add Configuration > JavaScript in Unity*, which writes this to `.vscode/launch.json`, and start it:

```json
{
  "version": "0.2.0",
  "configurations": [
    { "type": "jsengine", "request": "attach", "name": "JavaScript in Unity", "path": "${workspaceFolder}", "debugServer": 4711 }
  ]
}
```

`debugServer` is the port, and `path` the folder that the names of scripts start from. The game stands still while a script is stopped. It has to run before you attach.
