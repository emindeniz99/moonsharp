// DOMException, by https://webidl.spec.whatwg.org/#idl-DOMException : the error that the other parts throw. Without this text they throw an Error with the same name and message.
// JsWeb.DOMException(() => text), or JsPackage.Global("DOMException", () => text), which takes five times as long to make one.

const codes = ["", "IndexSizeError", "", "HierarchyRequestError", "WrongDocumentError", "InvalidCharacterError", "", "NoModificationAllowedError", "NotFoundError", "NotSupportedError",
	"InUseAttributeError", "InvalidStateError", "SyntaxError", "InvalidModificationError", "NamespaceError", "InvalidAccessError", "", "TypeMismatchError", "SecurityError", "NetworkError", "AbortError",
	"URLMismatchError", "QuotaExceededError", "TimeoutError", "InvalidNodeTypeError", "DataCloneError"];

// Fields that only this text sees, put on an object that Error has made: DOMException itself is no subclass of Error, only its prototype has that of Error behind it.
class Made { constructor(o) { return o; } }

class Fields extends Made {
	#name;
	#message;

	constructor(o, name, message) {
		super(o);
		this.#name = name;
		this.#message = message;
	}

	static name(o) { return o.#name; }
	static message(o) { return o.#message; }
}

export class DOMException {
	constructor(message = "", name = "Error") {
		message = `${message}`;
		name = `${name}`;
		const e = Reflect.construct(Error, [], new.target);

		if (typeof nativeTitle === "function")
			nativeTitle(e, message ? name + ": " + message : name);
		else {
			// The engine writes the first line of a stack when it is read first, and looks for properties that are no getters. The rest of the stack takes its time.
			Object.defineProperties(e, { name: { value: name, configurable: true }, message: { value: message, configurable: true } });
			e.stack;
			delete e.name;
			delete e.message;
		}

		return new Fields(e, name, message);
	}

	get name() { return Fields.name(this); }
	get message() { return Fields.message(this); }

	get code() {
		const code = codes.indexOf(Fields.name(this));
		return code > 0 ? code : 0;
	}
}

Object.setPrototypeOf(DOMException.prototype, Error.prototype);

for (const key of ["name", "message", "code"])
	Object.defineProperty(DOMException.prototype, key, { enumerable: true });

Object.defineProperty(DOMException.prototype, Symbol.toStringTag, { value: "DOMException", configurable: true });
const constants = ["", "INDEX_SIZE_ERR", "DOMSTRING_SIZE_ERR", "HIERARCHY_REQUEST_ERR", "WRONG_DOCUMENT_ERR", "INVALID_CHARACTER_ERR", "NO_DATA_ALLOWED_ERR", "NO_MODIFICATION_ALLOWED_ERR", "NOT_FOUND_ERR",
	"NOT_SUPPORTED_ERR", "INUSE_ATTRIBUTE_ERR", "INVALID_STATE_ERR", "SYNTAX_ERR", "INVALID_MODIFICATION_ERR", "NAMESPACE_ERR", "INVALID_ACCESS_ERR", "VALIDATION_ERR", "TYPE_MISMATCH_ERR", "SECURITY_ERR",
	"NETWORK_ERR", "ABORT_ERR", "URL_MISMATCH_ERR", "QUOTA_EXCEEDED_ERR", "TIMEOUT_ERR", "INVALID_NODE_TYPE_ERR", "DATA_CLONE_ERR"];

for (let k = 1; k < constants.length; k++)
	for (const o of [DOMException, DOMException.prototype])
		Object.defineProperty(o, constants[k], { value: k, enumerable: true });
