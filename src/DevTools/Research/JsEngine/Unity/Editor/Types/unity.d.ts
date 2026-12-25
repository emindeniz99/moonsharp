// getComponent of UnityTypes.cs. By the class it also says what comes back: self.getComponent(Monster).

interface Component {
	getComponent<T extends Component>(type: { prototype: T }): T | null;
	getComponent(name: string): any;
}

interface GameObject {
	getComponent<T extends Component>(type: { prototype: T }): T | null;
	getComponent(name: string): any;
}
