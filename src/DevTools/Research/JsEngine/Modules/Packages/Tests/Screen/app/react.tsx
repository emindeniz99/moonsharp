// React with a renderer of its own, on react-reconciler: the functions that it wants, over the boxes of C#.
import * as React from "react";
import Reconciler from "react-reconciler";
import { ConcurrentRoot, DefaultEventPriority, NoEventPriority } from "react-reconciler/constants.js";
import { makeApp } from "./app";

type Props = { [name: string]: any };
const none = {}, isListener = (name: string) => /^on[A-Z]/.test(name);
let priority = NoEventPriority;

function setProps(box: Box, before: Props, after: Props) {
	for (const name of new Set([...Object.keys(before), ...Object.keys(after)])) {
		if (name === "children" || before[name] === after[name]) continue;
		if (isListener(name)) box.listen(name.slice(2).toLowerCase(), after[name]);
		else box.set(name, after[name]);
	}
}

const renderer = Reconciler({
	rendererPackageName: "boxes", rendererVersion: "1", extraDevToolsConfig: null,
	supportsMutation: true, supportsPersistence: false, supportsHydration: false, isPrimaryRenderer: true, warnsIfNotActing: false,
	supportsMicrotasks: true, scheduleMicrotask: queueMicrotask, scheduleTimeout: setTimeout, cancelTimeout: clearTimeout, noTimeout: -1,
	createInstance(type: string, props: Props) { const box = new Box(type); setProps(box, none, props); return box; },
	createTextInstance(text: string) { const box = new Box("text"); box.text = text; return box; },
	appendInitialChild(parent: Box, child: Box) { parent.insert(child, null); },
	appendChild(parent: Box, child: Box) { parent.insert(child, null); },
	appendChildToContainer(parent: Box, child: Box) { parent.insert(child, null); },
	insertBefore(parent: Box, child: Box, before: Box) { parent.insert(child, before); },
	insertInContainerBefore(parent: Box, child: Box, before: Box) { parent.insert(child, before); },
	removeChild(parent: Box, child: Box) { parent.remove(child); },
	removeChildFromContainer(parent: Box, child: Box) { parent.remove(child); },
	clearContainer(parent: Box) { while (parent.firstChild) parent.remove(parent.firstChild); },
	commitUpdate(box: Box, _type: string, before: Props, after: Props) { setProps(box, before, after); },
	commitTextUpdate(box: Box, _before: string, after: string) { box.text = after; },
	finalizeInitialChildren: () => false, shouldSetTextContent: () => false, prepareForCommit: () => null, resetAfterCommit() { }, preparePortalMount() { },
	getRootHostContext: () => none, getChildHostContext: () => none, getPublicInstance: (box: Box) => box,
	getInstanceFromNode: () => null, beforeActiveInstanceBlur() { }, afterActiveInstanceBlur() { }, prepareScopeUpdate() { }, getInstanceFromScope: () => null, detachDeletedInstance() { },
	setCurrentUpdatePriority(p: number) { priority = p; }, getCurrentUpdatePriority: () => priority, resolveUpdatePriority: () => priority || DefaultEventPriority,
	trackSchedulerEvent() { }, resolveEventType: () => null, resolveEventTimeStamp: () => -1.1, shouldAttemptEagerTransition: () => false, requestPostPaintCallback() { },
	maySuspendCommit: () => false, maySuspendCommitOnUpdate: () => false, maySuspendCommitInSyncRender: () => false, preloadInstance: () => true, startSuspendingCommit: () => null, suspendInstance() { },
	suspendOnActiveViewTransition() { }, waitForCommitToBeReady: () => null, getSuspendedCommitReason: () => null,
	NotPendingTransition: null, HostTransitionContext: React.createContext(null), resetFormInstance() { }, bindToConsole: (method: string, args: any[]) => (console as any)[method].bind(console, ...args),
} as any);

const App = makeApp(React as any), root = new Box("root"), quiet = () => { };
screen.insert(root, null);
const container = renderer.createContainer(root, ConcurrentRoot, null, false, null, "", quiet, quiet, quiet, quiet);
const update = (element: any) => new Promise<void>(done => renderer.updateContainer(element, container, null, done));
update(<App />);
export const unmount = () => { update(null); };
