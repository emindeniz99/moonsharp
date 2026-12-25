# What the compiler expects of a parser

Today the tree is that of Acornima 1.9.1 (ESTree), and [Compiler.cs](Engine/Compiler.cs) and [Scopes.cs](Engine/Scopes.cs) show every node and field that is read. For a parser of
the engine's own I propose:

1. The same names and fields, so that it drops in by a change of the `using` line.
2. On each node a kind as an enum, for a `switch` without type tests, and `Start` and `End` as numbers in the source. Lists as arrays. Optional chaining as in ESTree.
3. No names are resolved in the parser. The compiler needs a walk over the children of a node that allocates nothing.
4. Types of TypeScript leave no node. Enums, namespaces, parameter properties and `import x =` have nodes of their own, which the compiler turns into code.
5. A syntax error is a result with a position and the message, not a .NET exception. The parser limits its depth itself.
6. A regular expression is its pattern and its flags as text; the compiler of the regular expressions checks them.
