# MoonSharp VSCode Debugger

This is an extension to allow debugging of MoonSharp scripts running inside other applications.

It requires the application to be embedding MoonSharp 1.8.0.0 (or later) and exposing the VSCode debugger extensions.


## Features supported

* All the scripts that the application attached, each as a thread of its own
* Breakpoints, with conditions, hit counts and log messages
* Stops on errors: all of them, or those that no `pcall` catches
* Call stack, with visualization of current coroutine
* Local variables, upvalues, globals, `self` and table contents, which can be changed
* Watches can contain free formed expressions, as long they do not call functions
* Inspection of values including internal ids


## Features not supported

* Column breakpoints: a line has one breakpoint
* Reloading a file in the application when it changes in the editor


## Screenshot

![Screenshot](src/moonsharp-vscode-debug/images/screenshot.png)


## How to use

1) Make sure the application you want to debug supports VSCode debugging.

2) Create a launch.json with these contents:

```
{
    "version": "0.2.0",
    "configurations": [
        {
            "name": "MoonSharp Attach",
            "type": "moonsharp-lua",
            "request": "attach",
            "debugServer": 41912,
            "path": "${workspaceFolder}",
            "stopOnEntry": false
        }
    ]
}
```

`debugServer` is the port that the application listens on. `path` is the folder that relative
names of scripts start from.

## Development

Build and package the extension with `npm`:

```bash
npm install
npm run compile
npm run package:vsix
```
