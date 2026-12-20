#!/usr/bin/env python3
"""Demonstrate FAT32 long file name support over the zeptoforth console.

Requires a build containing the long file name changes, with a current FAT32
filesystem set (fat32-tools::current-fs@ non-zero). All files are created in
one demo directory in the root of that filesystem, which is removed afterwards
unless --keep is given.

    python3 utils/lfn_demo.py /dev/ttyACM0
    python3 utils/lfn_demo.py COM5 --baud 115200 --keep
"""

import argparse
import re
import sys
import time
from dataclasses import dataclass
from typing import Optional

import serial

DEMO_DIR = "LFN Demo"
QUIET_SECONDS = 1.0
OK_SUFFIX = " ok"
CONTROL_CHARS = re.compile(r"[\x00-\x09\x0b\x0c\x0e-\x1f]")


@dataclass
class Step:
    """One console line, with what its output should contain."""
    title: str
    line: str
    expect: Optional[str] = None
    expect_error: bool = False


@dataclass
class Result:
    output: str
    ok: bool


class Console:
    """A zeptoforth console on a serial port."""

    def __init__(self, port, baud, timeout):
        self.port = serial.Serial(port, baud, timeout=0.1)
        self.timeout = timeout

    def sync(self):
        """Get to a clean prompt, discarding anything pending."""
        self.port.write(b"\r")
        self._read_until_done()

    def run(self, line):
        """Send a line and return its output, without the echo."""
        self.port.reset_input_buffer()
        self.port.write(line.encode("utf-8") + b"\r")
        text = self._read_until_done()
        ok = text.rstrip().endswith(OK_SUFFIX.strip())
        return Result(strip_echo(text, line), ok)

    def _read_until_done(self):
        """Read until the ok prompt, or until the console goes quiet."""
        data = b""
        start = last_data = time.monotonic()
        while time.monotonic() - start < self.timeout:
            chunk = self.port.read(256)
            if chunk:
                data += chunk
                last_data = time.monotonic()
                if clean(data).rstrip(" ").endswith(OK_SUFFIX + "\n"):
                    break
            elif data and time.monotonic() - last_data > QUIET_SECONDS:
                break
        return clean(data)


def clean(data):
    """Decode console output, dropping ACK/NAK and other control characters."""
    text = data.decode("utf-8", errors="replace").replace("\r", "")
    return CONTROL_CHARS.sub("", text)


def strip_echo(text, line):
    """Remove the echo of the sent line and the trailing ok."""
    text = text.replace(line, "", 1).rstrip()
    if text.endswith(OK_SUFFIX.strip()):
        text = text[: -len(OK_SUFFIX.strip())]
    return text.strip()


def path(name=""):
    """An absolute path inside the demo directory."""
    return f"/{DEMO_DIR}/{name}" if name else f"/{DEMO_DIR}"


def tool(word):
    return f"fat32-tools::{word}"


def create_file(name, content="x"):
    return f's" {content}" s" {path(name)}" {tool("create-file")}'


def exists(name):
    return f's" {path(name)}" {tool("exists?")} .'


def rename(old, new):
    return f's" {path(old)}" s" {new}" {tool("rename")}'


def move(old, new):
    return f's" {path(old)}" s" {path(new)}" {tool("move-entry")}'


def remove_file(name):
    return f's" {path(name)}" {tool("remove-file")}'


def list_demo_dir():
    return f's" {path()}" {tool("list-dir")}'


LONG_NAME = "A long file name with spaces.txt"
LONG_ALIAS = "ALONGF~1.TXT"
RENAMED = "Renamed to another long name.text"
SUB_DIR = "sub.dir v1.0"
UTF8_NAME = "na\u00efve caf\u00e9.txt"
EMOJI_NAME = "outside the BMP \U0001F600.txt"

CREATED_FILES = [
    RENAMED, "lower.txt", "UPPER.TXT", "Mixed.Case", "no extension",
    "archive.tar.gz", UTF8_NAME, EMOJI_NAME, f"{SUB_DIR}/inside a dotted directory.txt",
]


def setup_steps():
    return [
        Step("Create the demo directory",
             f's" {path()}" {tool("create-dir")}'),
    ]


def create_steps():
    return [
        Step("Long name with spaces", create_file(LONG_NAME, "hello")),
        Step("8.3 name in lower case (NT case flags, no long name entry)",
             create_file("lower.txt")),
        Step("8.3 name in upper case", create_file("UPPER.TXT")),
        Step("8.3 name in mixed case (long name entry, short MIXED.CAS)",
             create_file("Mixed.Case")),
        Step("File without an extension", create_file("no extension")),
        Step("Multiple dots", create_file("archive.tar.gz")),
        Step("Non-ASCII name as UTF-8", create_file(UTF8_NAME)),
        Step("Name outside the Basic Multilingual Plane (surrogate pair)",
             create_file(EMOJI_NAME)),
        Step("Directory name containing dots and a space",
             f's" {path(SUB_DIR)}" {tool("create-dir")}'),
        Step("Long name inside that directory",
             create_file(f"{SUB_DIR}/inside a dotted directory.txt")),
        Step("List the directory", list_demo_dir(), expect=LONG_NAME),
    ]


def lookup_steps():
    return [
        Step("Lookup is case-insensitive for ASCII",
             exists(LONG_NAME.upper()), expect="-1"),
        Step("Lookup by the 8.3 alias", exists(LONG_ALIAS), expect="-1"),
        Step("Read the file through its alias",
             f's" {path(LONG_ALIAS)}" {tool("list-file")}', expect="hello"),
        Step("Full details of a file, looked up in a different case",
             f's" {path(LONG_NAME.upper())}" {tool("show-file-info")}',
             expect=LONG_NAME),
        Step("A name which is not present", exists("not here.txt"),
             expect="0"),
    ]


def rename_steps():
    return [
        Step("Rename to another long name", rename(LONG_NAME, RENAMED)),
        Step("The old name is gone", exists(LONG_NAME), expect="0"),
        Step("The new name is present", exists(RENAMED), expect="-1"),
        Step("Rename to a name already in use is refused",
             rename(RENAMED, "lower.txt"),
             expect="already exists", expect_error=True),
        Step("List the directory", list_demo_dir(), expect=RENAMED),
    ]


def move_steps():
    moved = f"{SUB_DIR}/moved into the directory.txt"
    return [
        Step("Move a file into a directory under a new name",
             move(RENAMED, moved)),
        Step("It is gone from the old directory", exists(RENAMED),
             expect="0"),
        Step("It is present in the new directory", exists(moved),
             expect="-1"),
        Step("Moving a directory into itself is refused",
             move(SUB_DIR, f"{SUB_DIR}/inner"),
             expect="moved into itself", expect_error=True),
        Step("Move the file back", move(moved, RENAMED)),
        Step("It is back in the old directory", exists(RENAMED),
             expect="-1"),
    ]


def validation_steps():
    return [
        Step("A forbidden character is refused",
             create_file("bad*name.txt"),
             expect="unsupported filename", expect_error=True),
        Step("A trailing dot is refused", create_file("trailing."),
             expect="unsupported filename", expect_error=True),
    ]


def glob_steps():
    return [
        Step("Glob over long names",
             f's" {path("*.txt")}" [: cr type ;] {tool("glob")}',
             expect=UTF8_NAME),
        Step("Glob into the dotted directory",
             f's" {path("sub*/*")}" [: cr type ;] {tool("glob")}',
             expect="inside a dotted directory.txt"),
    ]


def cleanup_steps():
    steps = [Step(f"Remove {name}", remove_file(name))
             for name in CREATED_FILES]
    steps.append(Step("Remove the dotted directory",
                      f's" {path(SUB_DIR)}" {tool("remove-dir")}'))
    steps.append(Step("Remove the demo directory",
                      f's" {path()}" {tool("remove-dir")}'))
    return steps


def step_passed(step, result):
    if result.ok == step.expect_error:
        return False
    return step.expect is None or step.expect in result.output


def run_step(console, step):
    result = console.run(step.line)
    passed = step_passed(step, result)
    print(f"\n[{'PASS' if passed else 'FAIL'}] {step.title}")
    print(f"  > {step.line}")
    for line in result.output.splitlines():
        print(f"  {line}")
    return passed


def run_section(console, title, steps):
    """Run a section's steps, returning the number which failed."""
    print(f"\n=== {title} ===")
    return sum(not run_step(console, step) for step in steps)


def filesystem_set(console):
    result = console.run(f"{tool('current-fs@')} 0<> .")
    return result.ok and "-1" in result.output


def demo_dir_present(console):
    result = console.run(f's" {path()}" {tool("exists?")} .')
    return result.ok and "-1" in result.output


def glob_loaded(console):
    return console.run(f"' {tool('glob')} drop").ok


def demo_sections(console, keep):
    sections = [
        ("Setup", setup_steps()),
        ("Create", create_steps()),
        ("Lookup", lookup_steps()),
        ("Rename", rename_steps()),
        ("Move", move_steps()),
        ("Validation", validation_steps()),
    ]
    if glob_loaded(console):
        sections.append(("Glob", glob_steps()))
    else:
        print("\nglob is not loaded (extra/common/glob.fs); skipping it")
    if not keep:
        sections.append(("Cleanup", cleanup_steps()))
    return sections


def parse_args():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("port", help="serial port of the zeptoforth console")
    parser.add_argument("--baud", type=int, default=115200)
    parser.add_argument("--timeout", type=float, default=20.0,
                        help="seconds to wait for each line (default 20)")
    parser.add_argument("--keep", action="store_true",
                        help="leave the demo directory in place")
    return parser.parse_args()


def main():
    args = parse_args()
    console = Console(args.port, args.baud, args.timeout)
    console.sync()
    if not filesystem_set(console):
        sys.exit("No current FAT32 filesystem is set on the target "
                 "(fat32-tools::current-fs@ returned 0).")
    if demo_dir_present(console):
        sys.exit(f'"{path()}" already exists on the target; remove it first.')
    failures = sum(run_section(console, title, steps)
                   for title, steps in demo_sections(console, args.keep))
    print(f"\n{failures} step(s) failed" if failures else "\nAll steps passed")
    sys.exit(1 if failures else 0)


if __name__ == "__main__":
    main()
