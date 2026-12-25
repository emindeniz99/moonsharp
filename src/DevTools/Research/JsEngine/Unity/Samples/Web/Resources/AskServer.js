// The sample of the web: what a package of npm would do, with the parts that WebSample.cs gives to the engine.
export default class AskServer extends JsBehaviour {
	async start() {
		const address = new URL("?from=unity", "https://example.com/");

		try {
			const response = await fetch(address, { headers: { accept: "text/html" }, signal: AbortSignal.timeout(10000) });
			console.log(`${response.url} says ${response.status}, ${(await response.text()).length} characters`);
		} catch (e) {
			console.log(`${address} does not answer: ${e.message}`);
		}
	}
}
