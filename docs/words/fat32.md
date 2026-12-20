# FAT32 Support

zeptoforth includes FAT32 filesystem support combined with MBR partition table support on devices implementing the `<block-dev>` class defined in the module `block-dev` (currently only the `<sd>` class defined in the module `sd`). It supports creating files and directories, reading files and directories, writing files and (indirectly) directories, seeking in files, removing files and (empty) directories, and renaming and moving files and directories. It also supports parsing paths within filesystems. It supports reading partition table entries from the MBR, and uses these when initializing FAT32 filesystems.

Note that, prior to zeptoforth 1.7.0, files and directories did not need closing; it was merely up to the user to not carry out operations such as removing them and then carrying out other operations on them afterwards. This has changed; now files need to be closed with `close-file` and directories need to be closed with `close-dir`, followed by being destroyed with `destroy`, once one is done with them. Not doing so may result in undefined behavior, particularly if the space they occupied in RAM is reused afterwards.

There is a concept of a current directory for a given task. By default all tasks share the same current directory, and if the current directory is changed for one of them it is changed for all of them. However, if `with-current-dir` is called the current directory is only changed within the called xt, temporarily disconnecting it from the shared current directory. (Note that if a new task is started from within that xt, it will then share a current directory with the task in which it was set until the original xt exits.) Note that for filesystems other than that for which the current directory is set or if no current directory is set the current directory is treated as being identical as the root directory

### File and directory names

Long file names are supported. Names are passed and returned as UTF-8 and are converted automatically to and from the UTF-16 in which they are stored. A file or directory name may be up to 255 UTF-16 units long, which is at most 765 bytes of UTF-8; a character outside the Basic Multilingual Plane takes two units. The characters `"*/:<>?\|` and control characters are not permitted, and a name may not end in a space or a `.`. Files need not have an extension and directory names may contain `.`.

Names are matched case-insensitively for ASCII characters only; other characters must match exactly. An entry may also be referred to by its 8.3 short name.

A name in 8.3 form which is entirely in upper case, or whose base and extension are each entirely in lower case, is stored as a short entry alone, with the NT case flags recording lower case. Any other name is stored as long file name entries followed by a short entry. The short name is the name in upper case if the name has 8.3 form, and otherwise an alias with a numeric tail, e.g. `LONGFI~1.TXT`, which is unique in its directory.

The FAT32 layer keeps no name buffers of its own. Lookup and creation work on the name passed in, and names are read into a buffer supplied by the caller with `read-dir-name`.

### `fat32`

The `fat32` module contains the following words:

##### `x-sector-size-not-supported`
( -- )

Sector size exception.
  
##### `x-fs-version-not-supported`
( -- )

Filesystem version not supported exception.
  
##### `x-bad-info-sector`
( -- )

Bad info sector exception.
  
##### `x-no-clusters-free`
( -- )

No clusters free exception.
  
##### `x-file-name-format`
( -- )

Unsupported file name format exception. This is raised for names which are empty, are longer than 255 UTF-16 units, contain forbidden characters, end in a space or a `.`, or are not valid UTF-8.
  
##### `x-out-of-range-entry`
( -- )

Out of range directory entry index exception.
  
##### `x-out-of-range-partition`
( -- )

Out of range partition index exception.
  
##### `x-entry-not-found`
( -- )

Directory entry not found exception.
  
##### `x-entry-already-exists`
( -- )

Directory entry already exists exception.
  
##### `x-entry-not-file`
( -- )

Directory entry is not a file exception.
  
##### `x-entry-not-dir`
( -- )

Directory entry is not a directory exception.
  
##### `x-dir-is-not-empty`
( -- )

Directory is not empty exception.
  
##### `x-forbidden-dir`
( -- )

Directory name being changed or set is forbidden exception.
  
##### `x-empty-path`
( -- )

No file or directory referred to in path within directory exception.
  
##### `x-invalid-path`
( -- )

Invalid path exception. This is no longer raised, as the elements of a path are validated individually as file or directory names.

##### `x-not-open`
( -- )

Attempted to carry out an operation on a file or directory that is not open.

##### `x-shared-file`
( -- )

Attempted to carry out an operation on a file where the file must only be open once (i.e. truncate a file).

##### `x-open`
( -- )

Attempted to carry out an operation on a file or directory that is open (i.e. remove, rename, or move a file or directory).

##### `x-different-fs`
( -- )

Attempted to move a file or directory to a directory in a different filesystem.

##### `x-move-into-self`
( -- )

Attempted to move a directory into itself or into a directory it contains.

##### `max-file-name-size`
( -- bytes )

The size of a buffer which holds any file or directory name as UTF-8, 765 bytes.

##### `seek-set`
( -- whence )

Seek from the beginning of a file.

##### `seek-cur`
( -- whence )

Seek from the current position in a file

##### `seek-end`
( -- whence )

##### `<mbr>`

The master boot record class. This class is used to read a partition entry from for initializing a FAT32 filesystem.

The `<mbr>` class includes the following constructor:

##### `new`
( mbr-device mbr -- )

Construct an `<mbr>` instance with the block device *mbr-device*.

The `<mbr>` class includes the following methods:

##### `mbr-valid?`
( mbr -- valid? )

Is the MBR valid?

##### `partition@`
( partition index mbr -- )

Read a partition entry, with an index from 0 to 3.

##### `partition!`
( partition index mbr -- )

Write a partition entry, with an index from 0 to 3.

##### `<partition>`

The master boot record partition entry class. This class is used to read partition entries from the MBR partition table for initializing FAT32 filesystems.

The `<partition>` class includes the following members:

##### `partition-active`
( partition -- partition-active )

Partition active state.
    
##### `partition-type`
( partition -- partition-type )

Partition type.
    
##### `partition-first-sector`
( partition -- partition-first-sector )

Partition first sector index.
    
##### `partition-sectors`
( partition -- partition-sectors )

Partition sectors.
    
##### `partition-active?`
( partition -- active? )

Is the partition active?

##### `<base-fat32-fs>`
( -- class )

The base FAT32 filesystem class. This class is not to be instantiated by itself.

The `<base-fat32-fs>` class includes the following methods, which are implemented by its subclasses:

##### `root-dir@`
( dir fs -- )

Initialize a root directory of a FAT32 filesystem; the directory object must not be initialized already.

##### `current-dir@`
( dir fs -- )

Initialize a current directory of a FAT32 filesystem for the current task; the directory object must not be initialized already.

##### `with-root-path`
( c-addr u xt fs -- ) ( xt: c-addr' u' dir -- )

Parse a path starting at the root directory of a FAT32 filesystem, and pass the leaf's name along with a directory object containing that leaf (or which would contain said leaf if it did not exist already) to the passed in *xt*. Note that said directory object will be destroyed when *xt* returns. The passed in directory object will be closed when the called *xt* returns.

##### `root-path-exists?`
( c-addr u fs -- exists? )

Get whether a file or directory exists at the specified path starting at the root directory of a FAT32 filesystem.

##### `with-create-file-at-root-path`
( c-addr u xt fs -- ) ( xt: file -- )

Parse a path starting at the root directory of a FAT32 filesystem, and attempt to create a file in the leaf directory; if successful a file object for that file is passed to *xt*. The passed in file object will be closed when the called *xt* returns.

##### `with-open-file-at-root-path`
( c-addr u xt fs -- ) ( xt: file -- )

Parse a path starting at the root directory of a FAT32 filesystem, and attempt to open a file in the leaf directory; if successful a file object for that file is passed to *xt*. The passed in file object will be closed when the called *xt* returns.

##### `with-create-dir-at-root-path`
( c-addr u xt fs -- ) ( xt: dir -- )

Parse a path starting at the root directory of a FAT32 filesystem, and attempt to create a directory in the leaf directory; if successful a directory object for that directory is passed to *xt*. The passed in directory object will be closed when the called *xt* returns.

##### `with-open-dir-at-root-path`
( c-addr u xt fs -- ) ( xt: dir -- )

Parse a path starting at the root directory of a FAT32 filesystem, and attempt to open a directory in the leaf directory; if successful a directory object for that directory is passed to *xt*. The passed in directory object will be closed when the called *xt* returns.

##### `flush`
( fs -- )

Flush any dirty blocks cached by the underlying block device.

##### `fs-open?`
( fs -- open? )

Get whether any files or directories are open in a filesystem.

##### `<fat32-fs>`
( -- class )

The FAT32 filesystem class. This class implements `<base-fat32-fs>`.

The `<fat32-fs>` class includes the following constructor:

##### `new`
( partition device fs -- )

Construct an instance of the `<fat32-fs>` class with block device *device* and MBR partition entry *partition*. Note that after executing this the filesystem will be ready for use, and the block device must be in working order at this time.

##### `<fat32-file>`
( --  class )

The FAT32 file class.

The `<fat32-file>` class includes the following constructor:

##### `new`
( fs file -- )

Construct an instance of `<fat32-file>` with the FAT32 filesystem *fs*.

The `<fat32-file>` class includes the following methods:

##### `clone-file`
( new-file file -- )

Create a new file object identical to an already open file object. Note that the new file object must not have been instantiated already.

##### `close-file`
( file -- )

Close a file.

##### `file-open?`
( file -- open? )

Get whether a file is open.

##### `read-file`
( c-addr u file -- bytes )

Read data from a file.
    
##### `write-file`
( c-addr u file -- bytes )

Write data to a file.
    
##### `truncate-file`
( file -- )

Truncate a file.
    
##### `seek-file`
( offset whence file -- )

Seek in a file.
    
##### `tell-file`
( file -- offset )

Get the current offset in a file.
      
##### `file-size@`
( file -- bytes )

Get the size of a file.

##### `change-dir`
( dir -- )

Set the current directory for the current task and all tasks which share a current directory with that task

##### `with-dir`
( dir xt -- )

Set the current directory for the current task within an xt, restoring it afterwards even if an exception is raised.

##### `<fat32-dir>`

The FAT32 directory class.

The `<fat32-dir>` class includes the following constructor:

##### `new`
( fs file -- )

Construct an instance of `<fat32-dir>` with the FAT32 filesystem *fs*.

The `<fat32-dir>` class includes the following methods:

##### `clone-dir`
( new-dir dir -- )

Create a new directory object identical to an already open directory object. Note that the new directory object must not have been instantiated already.

##### `close-dir`
( dir -- )

Close a directory.

##### `dir-open?`
( dir -- open? )

Get whether a directory is open.

##### `with-path`
( c-addr u xt dir -- ) ( xt: c-addr' u' dir' -- )

Parse a path starting at a given directory, and pass the leaf's name along with a directory object containing that leaf (or which would contain said leaf if it did not exist already) to the passed in *xt*. Note that said directory object will be destroyed when *xt* returns unless it was the original directory object passed in.

##### `path-exists?`
( c-addr u dir -- exists? )

Get whether a file or directory exist at the specified path starting at a given directory.

##### `with-create-file-at-path`
( c-addr u xt dir -- ) ( xt: file -- )

Parse a path starting at a given directory, and attempt to create a file in the leaf directory; if successful a file object for that file is passed to *xt*. The passed in file object will be closed when the called *xt* returns.

##### `with-open-file-at-path`
( c-addr u xt dir -- ) ( xt: file -- )

Parse a path starting at a given directory, and attempt to open a file in the leaf directory; if successful a file object for that file is passed to *xt*. The passed in file object will be closed when the called *xt* returns.

##### `with-create-dir-at-path`
( c-addr u xt dir -- ) ( xt: dir' -- )

Parse a path starting at a given directory, and attempt to create a directory in the leaf directory; if successful a directory object for that directory is passed to *xt*. The passed in directory object will be closed when the called *xt* returns.

##### `with-open-dir-at-path`
( c-addr u xt dir -- ) ( xt: dir' -- )

Parse a path starting at a given directory, and attempt to open a directory in the leaf directory; if successful a directory object for that directory is passed to *xt*. The passed in directory object will be closed when the called *xt* returns.

##### `exists?`
( c-addr u dir -- exists? )

Get whether a directory contains a file or directory of the specified name.

##### `file?`
( c-addr u -- file? )

Get whether the entry in a directory with the specified name is a file.

##### `dir?`
( c-addr u -- dir? )

Get whether the entry in a directory with the specified name is a directory.

##### `read-dir`
( entry dir -- entry-read? )

Read an entry from a directory, and return whether an entry was read.
    
##### `create-file`
( c-addr u new-file dir -- )

Create a file. Note that *new-file* must not be initialized prior to use.
    
##### `open-file`
( c-addr u opened-file dir -- )

Open a file. Note that *opened-file* must not be initialized prior to use.
    
##### `remove-file`
( c-addr u dir -- )

Remove a file.
    
##### `create-dir`
( c-addr u new-dir dir -- )

Create a directory. Note that *new-dir* must not be initialized prior to use.
    
##### `open-dir`
( c-addr u opened-dir dir -- )

Open a directory. Note that *opened-dir* must not be initialized prior to use.
    
##### `remove-dir`
( c-addr u dir -- )

Remove a directory.
    
##### `read-dir-name`
( c-addr u entry dir -- c-addr u' entry-read? )

Read an entry from a directory as `read-dir` does, and also read its name into the buffer *c-addr* *u*. The name is the long file name if the entry has one and it fits in the buffer as UTF-8. Otherwise it is the short name, with the NT case flags applied, provided that the buffer is at least 12 bytes in size. If neither fits, or no entry was read, a length of zero is returned. A buffer of `max-file-name-size` bytes holds any long file name.

##### `lookup-dir-entry`
( c-addr u name-addr name-u entry dir -- name-addr name-u' )

Look up the entry named *c-addr* *u* in a directory and read it into *entry*, along with its name as stored into the buffer *name-addr* *name-u*. The name is returned as by `read-dir-name`. `x-entry-not-found` is raised if there is no such entry.

##### `rename`
( new-c-addr new-u c-addr u dir -- )

Rename a file or directory. `x-entry-already-exists` is raised if the new name is in use by another entry, and `x-open` is raised if the file or directory is open. The new directory entries are written before the old ones are removed, so the location of the entry in its directory may change.
    
##### `move-entry`
( new-c-addr new-u new-dir c-addr u dir -- )

Move the file or directory named *c-addr* *u* in *dir* to the directory *new-dir* under the name *new-c-addr* *new-u*. Both directories must be open and in the same filesystem. If they are the same directory this is equivalent to `rename`. `x-entry-already-exists` is raised if the new name is in use in *new-dir*, `x-open` is raised if the file or directory being moved is open, and `x-move-into-self` is raised if a directory would be moved into itself or a directory it contains. A moved directory's `..` entry is updated to refer to *new-dir*. The contents of a file or directory are not copied.

##### `dir-empty?`
( dir -- empty? )

Get whether a directory is empty.

##### `<fat32-entry>`
( -- class )

The FAT32 directory entry class.

The `<fat32-entry>` class has no constructor.

The `<fat32-entry>` class has the following members:

##### `short-file-name`
( entry -- short-file-name-addr )

This member is 8 bytes in size.

The short file name component, padded with spaces.

The first byte can have the special values:
$00: final entry in the directory entry table
$05: the initial byte is actually $35
$2E: the dot entry
$E5: the directory entry has been deleted

##### `short-file-ext`
( entry -- short-file-ext-addr )

This member is 3 bytes in size.

The short file extension component, padded with spaces.

##### `file-attributes`
( entry -- file-attributes-addr )

This member is 1 bytes in size.

The file attributes.

There are the following bits:
$01: read only
$02: hidden
$04: system (do not move in the filesystem)
$08: volume label
$10: subdirectory (subdirectories have a file size of zero)
$20: archive
$40: device
$80: reserved

##### `nt-vfat-case`
( entry -- nt-vfat-case-addr )

This member is 1 bytes in size.

Windows NT VFAT case information.

##### `create-time-fine`
( entry -- create-time-fine-addr )

This member is 1 bytes in size.

Create time file resolution, 10 ms increments, from 0 to 199.

##### `create-time-coarse`
( entry -- create-time-coarse-addr )

This member is 2 bytes in size.

Create time with coarse resolution, 2 s increments.

bits 15-11: hours (0-23)
bits 10-5: minutes (0-59)
bits 4-0: seconds / 2 (0-29)

##### `create-date`
( entry -- create-date-addr )

This member is 2 bytes in size.

Create date.

bits 15-9: year (0 = 1980)
bits 8-5: month (1-12)
bits 4-0: day (1-31)

##### `access-date`
( entry -- access-date-addr )

This member is 2 bytes in size.

Last access date.

bits 15-9: year (0 = 1980)
bits 8-5: month (1-12)
bits 4-0: day (1-31)

##### `first-cluster-high`
( entry -- first-cluster-high-addr )

This member is 2 bytes in size.

High two bytes of the first cluster number.

##### `modify-time-coarse`
( entry -- modify-time-coarse-addr )

This member is 2 bytes in size.

Last modify time with coarse resolution, 2 s increments.

bits 15-11: hours (0-23)
bits 10-5: minutes (0-59)
bits 4-0: seconds / 2 (0-29)

##### `modify-date`
( entry -- modify-date-addr )

This member is 2 bytes in size.

Last modify date.

bits 15-9: year (0 = 1980)
bits 8-5: month (1-12)
bits 4-0: day (1-31)

##### `first-cluster-low`
( entry -- first-cluster-low-addr )

This member is 2 bytes in size.

Low two bytes of the first cluster number.

##### `entry-file-size`
( entry -- entry-file-size-addr )

This member is 4 bytes in size.

The file size; is always 0 for subdirectories and volume labels.

##### `buffer>entry`
( addr entry -- )

Import a buffer into a directory entry.

##### `entry>buffer`
( addr entry -- )

Export a directory entry as a buffer.

##### `init-blank-entry`
( entry -- )

Initialize a blank directory entry.

##### `init-file-entry`
( file-size first-cluster c-addr u entry -- )

Initialize a file directory entry.

##### `init-dir-entry`
( first-cluster c-addr u entry -- )

Initialize a subdirectory directory entry.

##### `init-end-entry`
( entry -- )

Initialize an end directory entry.

##### `mark-entry-deleted`
( entry -- )

Mark a directory entry as deleted.

##### `entry-deleted?`
( entry -- deleted? )

Get whether a directory entry has been deleted.

##### `entry-end?`
( entry -- end? )

Get whether a directory entry is the last in a directory.

##### `entry-file?`
( entry -- file? )

Get whether a directory entry is for a file.

##### `entry-dir?`
( entry -- subdir? )

Get whether a directory entry is for a subdirectory.

##### `first-cluster@`
( entry -- cluster )

Get the first cluster index of a directory entry.

##### `first-cluster!`
( cluster entry -- )

Set the first cluster index of a directory entry.

##### `file-name!`
( c-addr u entry -- )

Set the short file name of a directory entry, converted from a normal string in 8.3 format. This does not create long file name entries.

##### `dir-name!`
( c-addr u entry -- )

Set the short directory name of a directory entry, converted from a normal string of up to eight characters. This does not create long file name entries.

##### `file-name@`
( c-addr u entry -- c-addr u' )

Get the short file name of a directory entry, converted to a normal string in upper case. A buffer of 12 bytes is sufficient. Use `read-dir-name` to get the long file name.

##### `create-date-time!`
( date-time entry -- )

Set the creation date/time of a directory entry, with second resolution.

##### `create-date-time@`
( date-time entry -- )

Get the creation date/time of a directory entry, with second resolution and day-of-the-week calculation.

##### `modify-date-time!`
( date-time entry -- )

Set the modification date/time of a directory entry, with two second resolution.

##### `modify-date-time@`
( date-time entry -- )

Get the modification date/time of a directory entry, with two second resolution and day-of-the-week calculation.
