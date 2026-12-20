# FAT32 Tools

zeptoforth comes with a variety of words for manipulating files and directories in FAT32 filesystems. Directories can be created, listed, removed, and renamed, and files can be created, appended, overwritten, dumped, removed, and renamed.

zeptoforth includes support for including code for execution within FAT32 filesystems. This includes support for handling nested included files, up to a maximum of eight included files. Note that including code is intended to only be done from within the main task, and undefined results may occur if done from within any other task.

### `fat32-tools`

The `fat32-tools` module contains the following words:

##### `x-fs-not-set`
( -- )

Current filesystem not set exception.

##### `x-current-path-too-long`
( -- )

Current path is too long (i.e. longer than 256 bytes)

##### `x-include-stack-overflow`
( -- )

Include stack overflow exception, raised if the number of nested includes exceeds eight includes.

##### `current-fs!`
( fs -- )

Set the current FAT32 filesystem. This filesystem is a subclass of `<base-fat32-fs>` in the `fat32` module.

##### `current-fs@`
( -- fs )

Get the current FAT32 filesystem. This filesystem is a subclass of `<base-fat32-fs>` in the `fat32` module.

##### `change-dir`
( addr bytes -- )

Set the current path for the current FAT32 filesystem.

##### `init-simple-fat32`
( write-through sck-pin tx-pin rx-pin cs-pin spi-device -- )

Simple SDHC/SDXC FAT32 card initializer; this creates a SDHC/SDXC card interface and FAT32 filesystem and, if successful, sets it as the current filesystem.

*sck-pin*, *tx-pin*, *rx-pin*, and *cs-pin* are the clock, transmit, receive, and chip select pins to use. *spi-device* is the SPI peripheral to use; it must match *sck-pin*, *tx-pin*, and *rx-pin*. *write-through* is whether to enable write-through; enabling write-through will result in greater data integrity in the case of failures, but slower performance. If write-through is not enabled, manually flushing at opportune moments is highly recommended.

Note that this permanently allots space for the FAT32 filesystem and its support structures in the current task's RAM dictionary.

##### `enable-echo`
( -- )

Enable echoing while loading code from a file. Note that echoing is enabled by default. Also note that a given number of enables require an equal number of disables to be canceled out.

##### `disable-echo`
( -- )

Disable echoing while loading code from a file. Note that a given number of disables require an equal number of enables to be canceled out.

##### `load-file`
( file -- )

Load code from a file in the FAT32 filesystem. Note that the file object will be duplicated in the process. The contents of the file will be echoed to the console as it is evaluated if echoing is enabled.

(Just to clarify, this accepts a `fat32::<fat32-file>` object address as an argument, *not* a file path, providing which would probably result in a hard fault. If you want to load code from a file by its path, use `included`.)

##### `included`
( path-addr path-u -- )

Load code from a file with the specified path in the current include FAT32 filesystem. The contents of the file will be echoed to the console as it is evaluated if echoing is enabled.

##### `include`
( "path" -- )

Load code from a file with the specified path as a token in the current include FAT32 filesystem. The contents of the file will be echoed to the console as it is evaluated if echoing is enabled.

##### `list-dir`
( path-addr path-u -- )

List a directory at the specified path, with one line of 80 columns per entry. Each line has the name, followed by `/` for a directory, then the file size and the modification time. The name is padded or truncated to 56 columns, counted in UTF-8 code points. The modification time is in the format used by `ls -l`: `Dec 20 09:05` if it is less than six months before the current date, and `Jun 30  2026` otherwise. Use `list-file-info` for the full name and times of an entry. Example output is in `docs/extra/list_dir_examples.md`.

##### `list-file-info`
( path-addr path-u -- )

List the details of a file or directory at the specified path in full: its name as stored, its short name, whether it is a file or directory, its size in bytes if it is a file, and its creation and modification date/times.

##### `create-file`
( data-addr data-u path-addr path-u -- )

Create a file at the specified path and write data to it.

##### `create-dir`
( path-addr path-u -- )

Create a directory at the specified path.

##### `copy-file`
( path-addr path-u new-path-addr new-path-u -- )

Copy a file from an existing path to a new path.

##### `append-file`
( data-addr data-u path-addr path-u -- )

Write data to the end of a file at the specified path.

##### `write-file`
( data-addr data-u path-addr path-u -- )

Overwrite a file at the specified path with data and then truncate it afterwards.

##### `write-file-window`
( data-addr data-u offset-u path-addr path-u -- )

Write data at an offset to a file at the specified path without truncating it.

##### `list-file`
( path-addr path-u -- )

List a file at the specified path on the console, converting lone LF characters to CRLF pairs.

##### `list-file-window`
( offset-u length-u path-addr path-u -- )

List a defined window in a file at the specified path on the console, converting lone LF characters to CRLF pairs.

##### `dump-file`
( path-addr path-u -- )

Dump the contents of a file at the specified path to the console as hexadecimal bytes plus ASCII.

##### `dump-file-window`
( offset-u length-u path-addr path-u -- )

Dump the contents of a defined window in a file at the specified path to the console as hexadecimal bytes plus ASCII

##### `dump-file-raw`
( path-addr path-u -- )

Dump the contents of a file at the specified path to the console as raw data, without processing.

##### `dump-file-raw-window`
( offset-u length-u path-addr path-u -- )

Dump the contents of a defined window in a file at the specified path to the console as raw data, without processing.

##### `dump-file-ascii`
( path-addr path-u -- )

Dump the contents of a file at the specified path to the console as ASCII.

##### `dump-file-ascii-window`
( offset-u length-u path-addr path-u -- )

Dump the contents of a defined window in a file at the specified path to the console as ASCII.

##### `dump-file-halfs`
( path-addr path-u -- )

Dump the contents of a file at the specified path to the console as hexadecimal halfwords plus ASCII.

##### `dump-file-halfs-window`
( offset-u length-u path-addr path-u -- )

Dump the contents of a defined window in a file at the specified path to the console as hexadecimal halfwords plus ASCII

##### `dump-file-cells`
( path-addr path-u -- )

Dump the contents of a file at the specified path to the console as hexadecimal cells plus ASCII.

##### `dump-file-cells-window`
( offset-u length-u path-addr path-u -- )

Dump the contents of a defined window in a file at the specified path to the console as hexadecimal cells plus ASCII

##### `read-file`
( buffer-addr buffer-u offset-u path-addr path-u -- read-u )

Read a file at the specified path, from an offset from the start of the file, to a fixed-sized buffer and return the length in bytes actually read.

##### `file-size@`
( path-addr path-u -- size-u )

Get the size in bytes of a file at the specified path.

##### `exists?`
( path-addr path-u -- exists? )

Get whether a file or directory exists at the specified path.

##### `remove-file`
( path-addr path-u -- )

Remove a file at the specified path.

##### `remove-dir`
( path-addr path-u -- )

Remove a directory at the specified path. Note that it must be empty aside from the `.` and `..` entries.

##### `rename`
( path-addr path-u new-name-addr new-name-u -- )

Rename a file or directory at the specified path to a new *name* (not path). Note that files' and directories' parent directories cannot be changed with this word. The new name may be a long file name. The file or directory must not be open, and the new name must not be in use.

##### `move-entry`
( path-addr path-u new-path-addr new-path-u -- )

Move a file or directory at the specified path to a new path in the current filesystem. The new path is the complete path including the new name, not the directory to move into. The file or directory must not be open, the new path must not be in use, and a directory cannot be moved into itself or a directory it contains.

##### `file?`
( path-addr path-u -- file? )

Get whether the entry at a specified path is a file.

##### `dir?`
( path-addr path-u -- dir? )

Get whether the entry at a specified path is a directory.

##### `ensure-safe-fs`
( -- )

Ensure safe external access to the current filesystem by ensuring that all files and directories are closed. This will block until all are closed. This will also reset the current directory to the current filesystem's root directory.
