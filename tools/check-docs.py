#!/usr/bin/env python3
"""Check the links between the documents, and keep the index of docs/MIGRATING.md.

    python3 tools/check-docs.py            every link and anchor in the .md files, pages that nothing links to, the index
    python3 tools/check-docs.py --index    writes the index anew first

It reads files only: links to the web are not tried. It ends with 1 when a file or a heading that a link names does not
exist, when no other document links to a page of docs/, or when the index is not the one that the headings give.
"""
import re
import subprocess
import sys
from pathlib import Path

REPO = Path(__file__).resolve().parents[1]
MIGRATING = REPO / "docs/MIGRATING.md"
BEGIN, END = "<!-- index: python3 tools/check-docs.py --index -->\n", "<!-- end of the index -->\n"

# The topic of an entry is the first whose words its heading has.
TOPICS = [
    ("Unity, IL2CPP and other platforms", r"unity|il2cpp|aot|trimm|platform name|\.NET 1[01]|dynamic code|2\.0\.0|first release"),
    ("JSON hosts, command line, browser and Java",
     r"^hosts? (json|contexts|choose|refuse)|of the hosts|the hosts refuse|json hosts|scripthost|worker|moonsharp-host|command line|the shell|validate|browser|host's error|host context"),
    ("Bytecode and register code", r"dump|binary chunk|binarychunks|register code|stack engine"),
    ("Debuggers", r"debugger"),
    ("Limits, memory and threads",
     r"\blimit(s|ed)?\b(?! and step)|memory|interrupt|counts? (as|less) work|thread|200 levels|tables can be read-only|warmup|instructions counted|source behind"),
    ("Modules: load and require", r"`(require|load|loadfile|dofile|package)\b"),
    ("C# API: Script, DynValue, Table, exceptions",
     r"script\.call|dynvalue|`closure|tablepair|objecttojson|`serialize`|scriptexecutioncontext|exception|stack trace|callstack|typed calls|decoratedmessage|read-only|colon behaviour"
     r"|luabase|for hosts|(?<!ended in a )tail call|argument object|function is refused|metatable of another script|of another `script` alone"),
    ("Coroutines and tasks", r"coroutine|yield|async|waits for"),
    ("C# types in scripts: members, overloads, conversions",
     r"clr|c#|userdata|overload|descriptor|converter|convert\b|registered|registration|delegate|\bevent|\benum|\bstructs?\b|hardwire|source generator|background optim"
     r"|extension method|\[out\]|propertytableassigner|compareto|static (field|members)|hide|hidden|reflection|`char|omitted|override"),
    ("Files, os and io", r"\bio\.|`?file[:s ]|\bos\.|standard streams"),
    ("Strings, patterns, numbers and JSON",
     r"string|pattern|gsub|tonumber|number|math|numeral|bit32|`%`|tostring|\\[uz]|nul |json|exponent"),
    ("Tables, pairs and sort", r"table|pairs|`next`|`#t`|rawequal|__len|keys set to nil"),
    ("Errors, messages and the debug library", r"error|pcall|traceback|message|assert|debug\.|position|blames"),
    ("The language", r""),
]


def slugs(text):
    """The anchors that GitHub gives to the headings of a document, and those that it sets itself."""
    seen, found = {}, set(re.findall(r'<a (?:id|name)="([^"]+)"', text))
    for line in re.findall(r"^#{1,6} +(.+?)#* *$", without_code(text), re.M):
        found.add(slug(line, seen))
    return found


def slug(heading, seen):
    text = re.sub(r"!?\[([^\]]*)\]\([^)]*\)", r"\1", heading).replace("`", "").strip().lower()
    text = re.sub(r"[^\w\- ]", "", text).replace(" ", "-")
    seen[text] = seen.get(text, -1) + 1
    return text if seen[text] == 0 else f"{text}-{seen[text]}"


def without_code(text):
    return re.sub(r"^( *)(```+)[^\n]*\n.*?^ *\2 *$", "", text, flags=re.M | re.S)


def index(text):
    """Every entry of MIGRATING.md under its topic, in the order of the page."""
    entries, seen = {name: [] for name, _ in TOPICS}, {}
    for line in re.findall(r"^#{1,6} +.+$", without_code(text), re.M):
        level, heading = line.split(" ", 1)
        anchor = slug(heading.strip(), seen)
        if level == "##" and heading != "Index by topic":
            name = next(name for name, words in TOPICS if re.search(words, heading, re.I))
            entries[name].append(f"- [{heading.strip()}](#{anchor})")
    parts = [f"<details><summary><b>{name}</b> ({len(items)})</summary>\n\n" + "\n".join(items) + "\n\n</details>\n"
             for name, items in entries.items() if items]
    return BEGIN + "".join(parts) + END


# The readme of the VS Code extension: its paths start at the root of the repository, as the packer of extensions wants them.
SKIPPED = "src/moonsharp-vscode-debug/"


def main():
    problems = []
    text = MIGRATING.read_text(encoding="utf-8")
    start, end = text.index(BEGIN), text.index(END) + len(END)
    wanted = index(text[:start] + text[end:])
    if "--index" in sys.argv[1:]:
        MIGRATING.write_text(text[:start] + wanted + text[end:], encoding="utf-8")
    elif text[start:end] != wanted:
        problems.append("docs/MIGRATING.md: the index is old; run python3 tools/check-docs.py --index")

    names = subprocess.check_output(["git", "ls-files", "-z", "--cached", "--others", "--exclude-standard", "*.md"], cwd=REPO, text=True)
    pages = {REPO / name: (REPO / name).read_text(encoding="utf-8-sig") for name in sorted(names.split("\0"))
             if name and not name.startswith(SKIPPED) and (REPO / name).exists()}
    anchors, linked, count = {page: slugs(text) for page, text in pages.items()}, set(), 0

    for page, text in pages.items():
        body = re.sub(r"(`+)(?!`).*?(?<!`)\1(?!`)", "", without_code(text)) if page != MIGRATING else without_code(text)
        for target in re.findall(r"\]\(<?([^)\s>]+)>?(?: +\"[^\"]*\")?\)", body) + re.findall(r"^\[[^\]]+\]: +(\S+)", body, re.M):
            if re.match(r"[a-z][a-z0-9+.-]*:", target, re.I):
                continue
            count += 1
            path, _, anchor = target.partition("#")
            file = (page.parent / path).resolve() if path else page
            if target.startswith("../../actions/"):
                continue  # a page of the repository on GitHub
            if not file.exists():
                problems.append(f"{page.relative_to(REPO)}: no such file: {target}")
            elif anchor and file in anchors and not re.fullmatch(r"L\d+(-L\d+)?", anchor) and anchor not in anchors[file]:
                problems.append(f"{page.relative_to(REPO)}: no such heading: {target}")
            if file != page:
                linked.add(file)

    for page in pages:
        if page.parent == REPO / "docs" and page not in linked:
            problems.append(f"{page.relative_to(REPO)}: no document links to it")

    print("\n".join(problems + [f"{count} links in {len(pages)} documents, {len(problems)} problems"]))
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
