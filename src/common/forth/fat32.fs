\ Copyright (c) 2022-2026 Travis Bemann
\
\ Permission is hereby granted, free of charge, to any person obtaining a copy
\ of this software and associated documentation files (the "Software"), to deal
\ in the Software without restriction, including without limitation the rights
\ to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
\ copies of the Software, and to permit persons to whom the Software is
\ furnished to do so, subject to the following conditions:
\ 
\ The above copyright notice and this permission notice shall be included in
\ all copies or substantial portions of the Software.
\ 
\ THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
\ IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
\ FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
\ AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
\ LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
\ OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
\ SOFTWARE.

compile-to-flash

begin-module fat32

  oo import
  lock import
  block-dev import
  rtc import
  task import
  closure import
  slock import
  alarm import
  
  \ Sector size exception
  : x-sector-size-not-supported ( -- ) ." sector sizes other than 512 are not supported" cr  ;
  
  \ Filesystem version not supported exception
  : x-fs-version-not-supported ( -- ) ." FAT32 version not supported" cr ;
  
  \ Bad info sector exception
  : x-bad-info-sector ( -- ) ." bad info sector" cr ;
  
  \ No clusters free exception
  : x-no-clusters-free ( -- ) ." no clusters free" cr ;
  
  \ Unsupported file name format exception
  : x-file-name-format ( -- ) ." unsupported filename" cr ;
  
  \ Out of range directory entry index exception
  : x-out-of-range-entry ( -- ) ." out of range directory entry" cr ;
  
  \ Out of range partition index exception
  : x-out-of-range-partition ( -- ) ." out of range partition" cr ;
  
  \ Directory entry not found exception
  : x-entry-not-found ( -- ) ." directory entry not found" cr ;
  
  \ Directory entry already exists exception
  : x-entry-already-exists ( -- ) ." directory entry already exists" cr ;
  
  \ Directory entry is not a file exception
  : x-entry-not-file ( -- ) ." directory entry not file" cr ;
  
  \ Directory entry is not a directory exception
  : x-entry-not-dir ( -- ) ." directory entry not directory" cr ;
  
  \ Directory is not empty exception
  : x-dir-is-not-empty ( -- ) ." directory is not empty" cr ;
  
  \ Directory name being changed or set is forbidden exception
  : x-forbidden-dir ( -- ) ." forbidden directory name" cr ;
  
  \ No file or directory referred to in path within directory exception
  : x-empty-path ( -- ) ." empty path" cr ;
  
  \ Invalid path exception
  : x-invalid-path ( -- ) ." invalid path" cr ;

  \ File or directory is not open exception
  : x-not-open ( -- ) ." file/directory is not open" cr ;

  \ File is shared exception
  : x-shared-file ( -- ) ." file is shared" cr ;

  \ File or directory is open exception
  : x-open ( -- ) ." file/directory is open" cr ;

  \ Directories are in different filesystems exception
  : x-different-fs ( -- ) ." directories are in different filesystems" cr ;

  \ Directory moved into itself exception
  : x-move-into-self ( -- ) ." directory cannot be moved into itself" cr ;
  
  \ Size of a buffer which holds any file name as UTF-8
  765 constant max-file-name-size

  \ Seek from the beginning of a file
  0 constant seek-set

  \ Seek from the current position in a file
  1 constant seek-cur

  \ Seek from the end of a file
  2 constant seek-end

  \ Partition is active
  $80 constant active-partition
  
  \ FAT32 with LBA partition type
  $0C constant fat32-lba-partition-type
  
  begin-module fat32-internal

    \ Set a default date/time (i.e. midnight 1 Jan 1980)
    : set-default-date-time { date-time -- }
      1980 date-time date-time-year !
      1 date-time date-time-month c!
      1 date-time date-time-day c!
      0 date-time date-time-hour c!
      0 date-time date-time-minute c!
      0 date-time date-time-second c!
      0 date-time date-time-msec h!
      date-time update-dotw
    ;
    
    \ The parent current directory
    variable parent-current-dir-var

    \ The current directory reference
    user current-dir-ref
    
    \ The sector scratchpad lock
    lock-size buffer: sector-scratchpad-lock
    
    \ The only supported sector size
    512 constant sector-size
    
    \ The only supported directory entry size
    32 constant entry-size
    
    \ Sector scratchpad buffer
    sector-size buffer: sector-scratchpad
    
    \ Unaligned halfword access
    : unaligned-h@ ( addr -- h ) dup c@ swap 1+ c@ 8 lshift or ;

    \ The saved init task hook
    variable saved-task-init-hook

    \ Initialize the current directory and the init task hook
    : do-current-dir-init ( -- )
      0 parent-current-dir-var !
      parent-current-dir-var current-dir-ref !
      task-init-hook @ saved-task-init-hook !
      [: { new-task }
        current-dir-ref @ new-task ['] current-dir-ref for-task!
        saved-task-init-hook @ ?dup if new-task swap execute then
      ;] task-init-hook !
    ;
    initializer do-current-dir-init
    
  end-module> import

  \ Master boot record class
  <object> begin-class <mbr>
  
    continue-module fat32-internal
    
      \ The device to which this master boot record belongs
      cell member mbr-device
      
    end-module

    \ Format an MBR
    method format-mbr ( mbr -- )
    
    \ Is the MBR valid
    method mbr-valid? ( mbr -- valid? )
    
    \ Read a partition entry
    method partition@ ( partition index mbr -- )
    
    \ Write a partition entry
    method partition! ( partition index mbr -- )
  end-class
  
  \ Partition class
  <object> begin-class <partition>
    \ Partition active state
    cell member partition-active
    
    \ Partition type
    cell member partition-type
    
    \ Partition first sector index
    cell member partition-first-sector
    
    \ Partition sectors
    cell member partition-sectors
    
    \ Is the partition active
    method partition-active? ( partition -- active? )
  end-class
  
  \ Base FAT32 filesystem class
  <object> begin-class <base-fat32-fs>

    continue-module fat32-internal

      \ Carry out an operation with a path
      method with-op-at-root-path ( c-addr u xt op-xt fs -- )
      
    end-module
    
    \ Get the root directory for a FAT32 filesystem
    method root-dir@ ( dir fs -- )

    \ Get the current directory for a FAT32 filesystem
    method current-dir@ ( dir fs -- )
    
    \ Find a file or directory in a path from the root directory
    method with-root-path ( c-addr u xt fs -- ) ( xt: c-addr' u' dir -- )

    \ Find whether a file or directory in a path from the root directory exists
    method root-path-exists? ( c-addr u fs -- exists?  )

    \ Create a file at a path from the root directory
    method with-create-file-at-root-path
    ( c-addr u xt fs -- ) ( xt: file -- )

    \ Open a file at a path from the root directory
    method with-open-file-at-root-path
    ( c-addr u xt fs -- ) ( xt: file -- )

    \ Create a directory at a path from the root directory
    method with-create-dir-at-root-path
    ( c-addr u xt fs -- ) ( xt: dir -- )

    \ Open a directory at a path from the root directory
    method with-open-dir-at-root-path
    ( c-addr u xt fs -- ) ( xt: dir -- )
    
    \ Flush the block device for a filesystem
    method flush ( fs -- )

    \ Get the actual filesystem
    method real-fs@ ( fs -- fs' )

    \ Get whether any files or directories are open
    method fs-open? ( fs -- open? )
    
  end-class
  
  \ Implement base FAT32 filesystem class
  <base-fat32-fs> begin-implement
    ' abstract-method define root-dir@
    ' abstract-method define with-root-path
    ' abstract-method define root-path-exists?
    ' abstract-method define flush
    ' abstract-method define fs-open?
  end-implement
  
  \ FAT32 filesystem class
  <base-fat32-fs> begin-class <fat32-fs>
  
    continue-module fat32-internal
    
      \ The device to which this filesystem belongs
      cell member fat32-device
      
      \ The first sector of the filesystem
      cell member first-sector
      
      \ The number of sectors per cluster
      cell member cluster-sectors
      
      \ The number of reserved sectors before the FAT's
      cell member reserved-sectors
      
      \ The number of FAT's
      cell member fat-count
      
      \ The total sector count
      cell member sector-count
      
      \ The number of sectors per FAT
      cell member fat-sectors
      
      \ The cluster to which the root directory belongs (usually 2)
      cell member root-dir-cluster
      
      \ The FAT32 filesystem info sector (usually 1)
      cell member info-sector
      
      \ The free cluster count (don't trust this value)
      cell member free-cluster-count
      
      \ The most recently allocated cluster, -1 for all sectors free
      \ (Don't trust this value)
      cell member recent-allocated-cluster

      \ The first open file
      cell member first-open-file

      \ The last open file
      cell member last-open-file

      \ The first open directory
      cell member first-open-dir

      \ The last open directory
      cell member last-open-dir

      \ The FAT32 filesystem lock
      lock-size member fat32-lock

      \ Execute with the FAT32 lock acquired
      method with-fat32-lock ( fs -- )
      
      \ Read the FAT32 filesystem info sector
      method read-info-sector ( fs -- )
      
      \ Write the FAT32 filesystem info sector
      method write-info-sector ( fs -- )
      
      \ Read a cluster link value from a FAT
      method fat@ ( cluster fat fs -- link )
      
      \ Write a cluster link value to a FAT
      method fat! ( link cluster fat fs -- )
      
      \ Write a cluster link value to all FAT's
      method all-fat! ( link cluster fs -- )
      
      \ Get the sector of a cluster in a FAT
      method cluster>fat-sector ( cluster fat fs -- sector )
      
      \ Get the starting sector of a cluster
      method cluster>sector ( cluster fs -- sector )
      
      \ Get a sector containing an offset within a cluster
      method cluster-offset>sector ( offset cluster fs -- sector )
      
      \ Get the cluster of a sector
      method sector>cluster ( sector fs -- cluster )
      
      \ Get the number of clusters
      method cluster-count@ ( fs -- count )
      
      \ Find a free cluster
      method find-free-cluster ( fs -- cluster )
      
      \ Allocate a free cluster
      method allocate-cluster ( fs -- cluster )
      
      \ Allocate a free cluster and link it to an preceding cluster
      method allocate-link-cluster ( cluster fs -- cluster' )
      
      \ Free a cluster
      method free-cluster ( cluster fs -- )
      
      \ Free a cluster chain (for freeing a file/directory)
      method free-cluster-chain ( cluster fs -- )
      
      \ Free all the clusters in a cluster chain except the first (for truncating a file)
      method free-cluster-tail ( cluster fs -- )
      
      \ Find the entry starting from a given cluster and index within the cluster
      method find-entry ( index cluster fs -- index cluster | -1 -1 )
      
      \ Read a directory entry at a cluster and index within the cluster
      method entry@ ( entry index cluster fs -- )
      
      \ Write a directory entry at a cluster and index within the cluster
      method entry! ( entry index cluster fs -- )
      
      \ Get the entry per directory cluster size
      method dir-cluster-entry-count@ ( fs -- count )
      
      \ Look up a directory entry by name
      method lookup-entry ( c-addr u cluster fs -- index cluster )

      \ Check whether a directory entry exists by name
      method entry-exists? ( c-addr u cluster fs -- exists? )
      
      \ Allocate a directory entry
      method allocate-entry ( cluster fs -- index cluster )
      
      \ Delete a directory entry
      method delete-entry ( index cluster fs -- )
      
      \ Expand a directory by one entry
      method expand-dir ( index cluster fs -- )

      \ Fill a directory cluster with end entries
      method init-dir-cluster ( cluster fs -- )

      \ Update a directory entry's modification date
      method update-entry-date-time ( index cluster fs -- )

      \ Get the open count for a file
      method file-open-count ( start-cluster fs -- count )

      \ Get the open count for a directory
      method dir-open-count ( start-cluster fs -- count )
    
    end-module
    
  end-class
  
  \ FAT32 file class
  <object> begin-class <fat32-file>
    
    continue-module fat32-internal
      
      \ Filesystem
      cell member file-fs

      \ File is open flag
      cell member file-open

      \ The previous open file
      cell member file-prev-open

      \ The next open file
      cell member file-next-open
      
      \ Parent directory index
      cell member file-parent-index
      
      \ Parent directory cluster
      cell member file-parent-cluster
      
      \ Starting cluster
      cell member file-start-cluster
      
      \ Current offset in a file
      cell member file-offset
      
      \ Current cluster in a file
      cell member file-current-cluster
      
      \ Current cluster index in a file
      cell member file-current-cluster-index
    
    end-module

    \ Clone a file
    method clone-file ( new-file file -- )
    
    \ Close a file
    method close-file ( file -- )
    
    \ Read data from a file
    method read-file ( c-addr u file -- bytes )
    
    \ Write data to a file
    method write-file ( c-addr u file -- bytes )
    
    \ Truncate a file
    method truncate-file ( file -- )
    
    \ Seek in a file
    method seek-file ( offset whence file -- )
    
    \ Get the current offset in a file
    method tell-file ( file -- offset )
      
    \ Get the size of a file
    method file-size@ ( file -- bytes )

    \ Get the filesystem of a file
    method file-fs@ ( file -- fs )

    \ Get whether a file is open
    method file-open? ( file -- open? )
    
    continue-module fat32-internal

      \ Register a file as open
      method register-file ( file -- )
      
      \ Do the work of creating a file
      method do-create-file ( c-addr u parent-dir file -- )
      
      \ Do the work of opening a file
      method do-open-file ( c-addr u parent-dir file -- )
      
      \ Read up to a sector in a file
      method read-file-sector ( c-addr u file -- bytes )
      
      \ Write up to a sector in a file
      method write-file-sector ( c-addr u file -- bytes )
      
      \ Actually seek in a file
      method do-seek-file ( offset file -- )
      
      \ Set the size of a file
      method file-size! ( bytes file -- )
      
      \ Get the current sector in a file
      method current-file-sector@ ( file -- sector )
      
      \ Advance the current cluster if at the end of the current cluster
      method advance-cluster ( file -- )
      
      \ Expand a file
      method expand-file ( file -- )
      
    end-module
    
  end-class
  
  \ FAT32 directory class
  <object> begin-class <fat32-dir>
    
    continue-module fat32-internal
    
      \ Filesystem
      cell member dir-fs

      \ Directory is open flag
      cell member dir-open

      \ The previous open directory
      cell member dir-prev-open

      \ The next open directory
      cell member dir-next-open
      
      \ Parent directory index
      cell member dir-parent-index
      
      \ Parent directory cluster
      cell member dir-parent-cluster
      
      \ Starting cluster
      cell member dir-start-cluster
      
      \ Current offset in a directory in entries
      cell member dir-offset
      
      \ Current cluster in a directory
      cell member dir-current-cluster
      
      \ Current cluster index in a directory
      cell member dir-current-cluster-index
      
    end-module

    \ Clone a directory
    method clone-dir ( new-dir dir -- )

    \ Close a directory
    method close-dir ( dir -- )
    
    \ Find a file or directory in a path from a directory
    method with-path ( c-addr u xt dir -- ) ( xt: c-addr' u' dir' -- )

    \ Find whether a file or directory in a path from a directory exists
    method path-exists? ( c-addr u dir -- exists? )

    \ Create a file at a path from the directory
    method with-create-file-at-path
    ( c-addr u xt fs -- ) ( xt: file -- )

    \ Open a file at a path from the directory
    method with-open-file-at-path
    ( c-addr u xt fs -- ) ( xt: file -- )

    \ Create a directory at a path from the directory
    method with-create-dir-at-path
    ( c-addr u xt fs -- ) ( xt: dir -- )

    \ Open a directory at a path from the directory
    method with-open-dir-at-path
    ( c-addr u xt fs -- ) ( xt: dir -- )
    
    \ Read an entry from a directory, and return whether an entry was read
    method read-dir ( entry dir -- entry-read? )

    \ Read an entry from a directory along with its name, and return whether
    \ an entry was read; the name is the long file name if there is one which
    \ fits in the buffer, or else the short name
    method read-dir-name ( c-addr u entry dir -- c-addr u' entry-read? )

    \ Look up an entry in a directory by name, reading the entry along with
    \ its name as stored
    method lookup-dir-entry
    ( c-addr u name-addr name-u entry dir -- name-addr name-u' )
    
    \ Create a file
    method create-file ( c-addr u new-file dir -- )
    
    \ Open a file
    method open-file ( c-addr u opened-file dir -- )
    
    \ Remove a file
    method remove-file ( c-addr u dir -- )
    
    \ Create a directory
    method create-dir ( c-addr u new-dir dir -- )
    
    \ Open a directory
    method open-dir ( c-addr u opened-dir dir -- )
    
    \ Remove a directory
    method remove-dir ( c-addr u dir -- )
    
    \ Rename a file or directory
    method rename ( new-c-addr new-u c-addr u dir -- )

    \ Move a file or directory to another directory under a new name
    method move-entry ( new-c-addr new-u new-dir c-addr u dir -- )
    
    \ Get whether a directory is empty
    method dir-empty? ( dir -- empty? )

    \ Get whether a directory entry exists
    method exists? ( c-addr u dir -- exists? )

    \ Get whether a directory entry is a file
    method file? ( c-addr u dir -- file? )

    \ Get whether a directory entry is a directory
    method dir? ( c-addr u dir -- dir? )
    
    \ Get the filesystem of a directory
    method dir-fs@ ( dir -- fs )

    \ Get whether a directory is open
    method dir-open? ( dir -- open? )
    
    continue-module fat32-internal

      \ Register a directory as open
      method register-dir ( dir -- )
      
      \ Do the work of creating a directory with . and .. entries
      method do-create-dir ( c-addr u parent-dir dir -- )
      
      \ Do the work of creating a directory without any . or .. entries
      method do-create-dir-raw ( c-addr u parent-dir dir -- )
      
      \ Create . directory entry
      method do-create-dot-entry ( dir -- )
      
      \ Create .. directory entry
      method do-create-dot-dot-entry ( parent-dir dir -- )
      
      \ Do the work of opening a directory
      method do-open-dir ( c-addr u parent-dir dir -- )

      \ Update directory modification date/time
      method update-dir-date-time ( dir -- )

      \ Delete a long file name
      method remove-lfn ( entry-index entry-cluster dir -- )
      
    end-module
    
  end-class
  
  \ FAT32 directory entry class
  <object> begin-class <fat32-entry>
    \ The short file name component, padded with spaces
    \
    \ The first byte can have the special values:
    \ $00: final entry in the directory entry table
    \ $05: the initial byte is actually $35
    \ $2E: the dot entry
    \ $E5: the directory entry has been deleted
    8 member short-file-name
    
    \ The short file extension component, padded with spaces
    3 member short-file-ext
    
    \ The file attributes
    \
    \ There are the following bits:
    \ $01: read only
    \ $02: hidden
    \ $04: system (do not move in the filesystem)
    \ $08: volume label
    \ $10: subdirectory (subdirectories have a file size of zero)
    \ $20: archive
    \ $40: device
    \ $80: reserved
    1 member file-attributes
    
    \ Windows NT VFAT case information
    1 member nt-vfat-case
    
    \ Create time file resolution, 10 ms increments, from 0 to 199
    1 member create-time-fine
    
    \ Create time with coarse resolution, 2 s increments
    \
    \ bits 15-11: hours (0-23)
    \ bits 10-5: minutes (0-59)
    \ bits 4-0: seconds / 2 (0-29)
    2 member create-time-coarse
    
    \ Create date
    \
    \ bits 15-9: year (0 = 1980)
    \ bits 8-5: month (1-12)
    \ bits 4-0: day (1-31)
    2 member create-date
    
    \ Last access date
    \
    \ bits 15-9: year (0 = 1980)
    \ bits 8-5: month (1-12)
    \ bits 4-0: day (1-31)
    2 member access-date
    
    \ High two bytes of the first cluster number
    2 member first-cluster-high
    
    \ Last modify time with coarse resolution, 2 s increments
    \
    \ bits 15-11: hours (0-23)
    \ bits 10-5: minutes (0-59)
    \ bits 4-0: seconds / 2 (0-29)
    2 member modify-time-coarse
    
    \ Last modify date
    \
    \ bits 15-9: year (0 = 1980)
    \ bits 8-5: month (1-12)
    \ bits 4-0: day (1-31)
    2 member modify-date
    
    \ Low two bytes of the first cluster number
    2 member first-cluster-low
    
    \ The file size; is always 0 for subdirectories and volume labels
    4 member entry-file-size
    
    \ Import a buffer into a directory entry
    method buffer>entry ( addr entry -- )
    
    \ Export a directory entry as a buffer
    method entry>buffer ( addr entry -- )
    
    \ Initialize a blank directory entry
    method init-blank-entry ( entry -- )
    
    \ Initialize a file directory entry
    method init-file-entry ( file-size first-cluster c-addr u entry -- )
    
    \ Initialize a subdirectory directory entry
    method init-dir-entry ( first-cluster c-addr u entry -- )
    
    \ Initialize an end directory entry
    method init-end-entry ( entry -- )
    
    \ Mark a directory entry as deleted
    method mark-entry-deleted ( entry -- )
    
    \ Get whether a directory entry has been deleted
    method entry-deleted? ( entry -- deleted? )
    
    \ Get whether a directory entry is the last in a directory
    method entry-end? ( entry -- end? )
    
    \ Get whether a directory entry is for a file
    method entry-file? ( entry -- file? )
    
    \ Get whether a directory entry is for a subdirectory
    method entry-dir? ( entry -- subdir? )

    \ Get whether a directory entry is for a long file name
    method entry-lfn? ( entry -- lfn? )

    \ Get the sequence number of a long file name entry
    method entry-lfn-seq@ ( entry -- seq )

    \ Get whether a long file name entry is the last one (note that this is
    \ stored first in the directory structure)
    method entry-lfn-end? ( entry -- end? )
    
    \ Get the first cluster index of a directory entry
    method first-cluster@ ( entry -- cluster )
    
    \ Set the first cluster index of a directory entry
    method first-cluster! ( cluster entry -- )
    
    \ Set the file name of a directory entry, converted from a normal string
    method file-name! ( c-addr u entry -- )
    
    \ Set the directory name of a directory entry, converted from a normal string
    method dir-name! ( c-addr u entry -- )
    
    \ Get the file name of a directory entry, converted to a normal string
    method file-name@ ( c-addr u entry -- c-addr u' )
    
    \ Set the creation date/time of an entry
    method create-date-time! ( date-time entry -- )

    \ Get the creation date/time of an entry
    method create-date-time@ ( date-time entry -- )

    \ Set the modification date/time of an entry
    method modify-date-time! ( date-time entry -- )

    \ Get the modification date/time of an entry
    method modify-date-time@ ( date-time entry -- )
    
  end-class
  
  continue-module fat32-internal
    
    \ Is a cluster free?
    : free-cluster? ( cluster-link -- free? ) $0FFFFFFF and 0= ;
    
    \ Is a cluster an end cluster?
    : end-cluster? ( cluster-link -- end? ) $0FFFFFF8 and $0FFFFFF8 = ;
    
    \ Is cluster a linked cluster?
    : link-cluster? ( cluster-link -- link? )
      $0FFFFFFF and dup $00000002 >= swap $0FFFFFEF <= and
    ;
    
    \ Get the link of a linked cluster
    : cluster-link ( cluster-link -- cluster ) $0FFFFFFF and ;
    
    \ Free cluster marker
    $00000000 constant free-cluster-mark
    
    \ End cluster marker
    $0FFFFFF8 constant end-cluster-mark
    
    \ Count the number of spaces from the end of a string
    : count-end-spaces ( c-addr u -- u' )
      0 begin over 0> while ( c-addr u u' )
        -rot 1- -rot dup c@ $20 = if ( u u' c-addr )
          1+ rot rot 1+
        else
          1+ rot rot drop 0
        then ( c-addr u u' )
      repeat
      nip nip
    ;
    
    \ Strip the spaces from the end of a string
    : strip-end-spaces ( c-addr u -- c-addr u' ) 2dup count-end-spaces - ;
    
    \ Write a string into another string, limited by its size, and return the remaining buffer
    : >string ( c-addr u c-addr' u' -- c-addr'' u'' )
      2dup 2>r rot min dup >r move r> 2r> 2 pick - swap rot + swap
    ;
    
    \ Find the index of a dot in a string
    : dot-index ( c-addr u -- u' | -1 )
      0 begin over 0> while
        2 pick c@ [char] . = if nip nip exit else 1+ rot 1+ rot 1- rot then
      repeat
      2drop drop -1
    ;
    
    \ Get the dot count in a string
    : dot-count ( c-addr u -- count )
      0 begin over 0> while
        2 pick c@ [char] . = if 1+ then rot 1+ rot 1- rot
      repeat
      nip nip
    ;
    
    \ Validate a filename character
    : validate-file-name-char ( c -- )
      s\" \"*/:<>?\\|" begin ?dup while
        over c@ 3 pick <> averts x-file-name-format 1- swap 1+ swap
      repeat
      2drop
    ;
    
    \ Validate filename characters
    : validate-file-name-chars ( c-addr u -- )
      begin ?dup while
        over c@ validate-file-name-char 1- swap 1+ swap
      repeat
      drop
    ;
    
    \ Convert a character to uppercase
    : upcase-char ( c -- c' )
      dup [char] a >= over [char] z <= and if
        [char] a - [char] A +
      then
    ;
    
    \ Convert a string to uppercase
    : upcase-string ( c-addr u xt -- )
      over [: ( c-addr u xt buffer )
        3 roll over 4 pick move ( u xt buffer )
        2 pick 0 ?do dup i + c@ upcase-char over i + c! loop ( u xt buffer )
        -rot execute ( )
      ;] with-allot ( )
    ;
    
    \ Validate a filename
    : validate-file-name { addr bytes -- }
      addr bytes validate-file-name-chars
      bytes 12 <= averts x-file-name-format
      addr bytes dot-count 1 = averts x-file-name-format
      addr bytes dot-index { index }
      index 0> averts x-file-name-format
      index 8 <= averts x-file-name-format
      bytes index - 4 <= averts x-file-name-format
      bytes index - 1 > averts x-file-name-format
    ;
    
    \ Validate a directory name
    : validate-dir-name ( c-addr u -- )
      2dup validate-file-name-chars
      2dup s" ." equal-strings? not if
        2dup s" .." equal-strings? not if
          2dup dot-count 0= averts x-file-name-format
          nip 8 <= averts x-file-name-format
        else
          2drop
        then
      else
        2drop
      then
    ;
    
    \ Check whether a directory name is forbidden?
    : forbidden-dir? ( c-addr u -- forbidden? )
      s" ." 2over equal-strings? if
        2drop true
      else
        s" .." equal-strings?
      then
    ;
    
    \ Find a path separator
    : find-path-separator ( c-addr u -- index | -1 )
      0 begin over 0> while
        2 pick c@ [char] / = if nip nip exit else 1+ rot 1+ rot 1- rot then
      repeat
      2drop drop -1
    ;
    
    \ Strip a final path separator
    : strip-final-path-separator ( c-addr u -- c-addr' u' )
      begin dup 0> while
        2dup 1- + c@ [char] / = if 1- else exit then
      repeat
    ;
    
    \ Validate a path; the elements of a path are validated individually when
    \ they are looked up or created
    : validate-path ( c-addr u -- ) 2drop ;

    \ Get whether a path is from root
    : root-path? ( addr bytes -- root-path? )
      0> if c@ [char] / = else drop false then
    ;
    
    \ Get whether a path is root or empty
    : root-or-empty? ( addr bytes -- root? )
      over + swap ?do i c@ [char] / <> if unloop false exit then loop true
    ;
    
    \ Maximum long file name length in UTF-16 units
    255 constant max-lfn-chars

    \ UTF-16 units per long file name entry
    13 constant lfn-entry-chars

    \ Attributes marking a long file name entry
    $0F constant lfn-attributes

    \ Flag in the sequence byte of the last (physically first) long file name
    \ entry
    $40 constant lfn-last-flag

    \ Mask of the sequence number in the sequence byte
    $3F constant lfn-seq-mask

    \ Size of a short name without a dot
    11 constant short-name-size

    \ NT case flags for a lower case short name base and extension
    $08 constant lower-base-flag
    $10 constant lower-ext-flag

    \ Subdirectory attribute
    $10 constant dir-attribute

    \ Highest numeric tail used for a short name alias
    999999 constant max-alias-tail

    \ Default date of a directory entry, 1 January 1980
    1 5 lshift 1 or constant default-entry-date

    \ Size of a scratchpad containing a raw entry followed by a short name
    entry-size short-name-size + constant name-scratch-size

    \ Write an unaligned halfword
    : unaligned-h! ( h addr -- ) 2dup c! swap 8 rshift swap 1+ c! ;

    \ Is the byte at an address a UTF-8 continuation byte?
    : continuation? ( addr -- continuation? ) c@ $C0 and $80 = ;

    \ Get the size of a UTF-8 sequence from its lead byte, or 0 if it is not
    \ the lead byte of a multiple-byte sequence
    : utf8-sequence-size ( lead -- size | 0 )
      dup $E0 and $C0 = if drop 2 exit then
      dup $F0 and $E0 = if drop 3 exit then
      $F8 and $F0 = if 4 else 0 then
    ;

    \ Decode one UTF-8 character into a code point
    : utf8-next { addr bytes -- addr' bytes' c }
      addr c@ { lead }
      lead $80 < if addr 1+ bytes 1- lead exit then
      lead utf8-sequence-size { size }
      size 0<> size bytes <= and averts x-file-name-format
      lead $FF size 1+ rshift and { c }
      size 1 ?do
        addr i + continuation? averts x-file-name-format
        c 6 lshift addr i + c@ $3F and or to c
      loop
      c $D800 < c $DFFF > or averts x-file-name-format
      c $10FFFF <= averts x-file-name-format
      addr size + bytes size - c
    ;

    \ Get the size of a code point encoded as UTF-16 in units
    : utf16-size ( c -- units ) $10000 < if 1 else 2 then ;

    \ Is a UTF-16 unit a high surrogate?
    : high-surrogate? ( unit -- high? ) $FC00 and $D800 = ;

    \ Is a UTF-16 unit a low surrogate?
    : low-surrogate? ( unit -- low? ) $FC00 and $DC00 = ;

    \ Combine a surrogate pair into a code point
    : surrogates>code ( high low -- c )
      $3FF and swap $3FF and 10 lshift or $10000 +
    ;

    \ Are there UTF-16 units left in a UTF-8 string being converted?
    : utf16-more? ( bytes pending -- more? ) 0<> swap 0> or ;

    \ Get the next UTF-16 unit of a UTF-8 string; pending is the low
    \ surrogate still to be returned after a high surrogate, or 0
    : utf16-next { addr bytes pending -- addr' bytes' pending' unit }
      pending 0<> if addr bytes 0 pending exit then
      addr bytes utf8-next { c }
      c $10000 < if 0 c exit then
      c $10000 - to c
      c $3FF and $DC00 or c 10 rshift $D800 or
    ;

    \ Skip a number of UTF-16 units of a UTF-8 string
    : utf16-skip { addr bytes count -- addr' bytes' pending }
      0 { pending }
      begin count 0> bytes pending utf16-more? and while
        addr bytes pending utf16-next drop to pending to bytes to addr
        -1 +to count
      repeat
      addr bytes pending
    ;

    \ Count the UTF-16 units a UTF-8 string converts to
    : utf16-unit-count ( addr bytes -- count )
      0 >r
      begin dup 0> while utf8-next utf16-size r> + >r repeat
      2drop r>
    ;

    \ Get the size of a code point encoded as UTF-8
    : utf8-size ( c -- bytes )
      dup $80 < if drop 1 exit then
      dup $800 < if drop 2 exit then
      $10000 < if 3 else 4 then
    ;

    \ Encode the continuation bytes of a code point as UTF-8
    : utf8-continuation! { c addr count -- }
      count 0 ?do
        c count 1- i - 6 * rshift $3F and $80 or addr i + c!
      loop
    ;

    \ Encode a code point as UTF-8
    : utf8! { c addr -- }
      c utf8-size { size }
      size 1 = if c addr c! exit then
      c size 1- 6 * rshift $FF00 size rshift $FF and or addr c!
      c addr 1+ size 1- utf8-continuation!
    ;

    \ Convert a character to lowercase
    : downcase-char ( c -- c' )
      dup [char] A >= over [char] Z <= and if $20 + then
    ;

    \ Convert a string to lowercase in place
    : downcase-string ( c-addr u -- )
      over + swap ?do i c@ downcase-char i c! loop
    ;

    \ Validate a long file name character
    : validate-long-name-char ( c -- )
      dup $20 >= averts x-file-name-format
      dup $7F <> averts x-file-name-format
      validate-file-name-char
    ;

    \ Validate a file or directory name; . and .. are accepted
    : validate-name { addr bytes -- }
      bytes 0> averts x-file-name-format
      addr bytes forbidden-dir? if exit then
      addr bytes + 1- c@ dup $20 <> swap [char] . <> and
      averts x-file-name-format
      addr bytes 0 { cur-addr cur-bytes count }
      begin cur-bytes 0> while
        cur-addr cur-bytes utf8-next { c }
        to cur-bytes to cur-addr
        c validate-long-name-char
        c utf16-size +to count
      repeat
      count max-lfn-chars <= averts x-file-name-format
    ;

    \ Validate the name of a file or directory to create
    : validate-new-name ( c-addr u -- )
      2dup validate-name forbidden-dir? triggers x-forbidden-dir
    ;

    \ Is a character permitted in a short name, the dot separator excepted?
    : short-char? ( c -- short? )
      dup $20 > over $7F < and if
        s" +,;=[]." begin ?dup while
          over c@ 3 pick = if 2drop drop false exit then
          1- swap 1+ swap
        repeat
        2drop true
      else
        drop false
      then
    ;

    \ Convert a name into an upper case short name without a dot if it has 8.3
    \ form disregarding case
    : name>short { addr bytes short -- short? }
      short short-name-size $20 fill
      addr bytes forbidden-dir? if addr short bytes move true exit then
      0 false 0 { fill-index in-ext? index }
      begin index bytes < while
        addr index + c@ { c }
        c [char] . = if
          in-ext? fill-index 0= or if false exit then
          true to in-ext? 8 to fill-index
        else
          c short-char? not if false exit then
          fill-index in-ext? if short-name-size else 8 then >= if
            false exit
          then
          c upcase-char short fill-index + c!
          1 +to fill-index
        then
        1 +to index
      repeat
      true
    ;

    \ Get the case of a portion of a name; bit 0 is set if it contains lower
    \ case characters and bit 1 is set if it contains upper case characters
    : portion-case { addr bytes -- case-bits }
      0 { case-bits }
      begin bytes 0> while
        addr c@ { c }
        c [char] a >= c [char] z <= and if case-bits 1 or to case-bits then
        c [char] A >= c [char] Z <= and if case-bits 2 or to case-bits then
        1 +to addr -1 +to bytes
      repeat
      case-bits
    ;

    \ Get the NT case flags of a name in 8.3 form; exact? is false if the base
    \ or the extension is in mixed case, as that needs a long file name
    : short-case-flags { addr bytes -- flags exact? }
      addr bytes dot-index { dot }
      dot -1 = if bytes to dot then
      addr dot portion-case { base-case }
      dot bytes < if addr dot + 1+ bytes dot - 1- portion-case else 0 then
      { ext-case }
      base-case 1 = if lower-base-flag else 0 then
      ext-case 1 = if lower-ext-flag else 0 then or
      base-case 3 <> ext-case 3 <> and
    ;

    \ Get the checksum of a short name
    : short-checksum ( short -- sum )
      0 short-name-size 0 ?do
        dup 1 and 7 lshift swap 1 rshift or over i + c@ + $FF and
      loop
      nip
    ;

    \ Get the short name of a directory entry
    : entry-short@ ( short entry -- )
      2dup short-file-name swap 8 move short-file-ext swap 8 + 3 move
    ;

    \ Set the short name of a directory entry
    : entry-short! ( short entry -- )
      2dup short-file-name 8 move swap 8 + swap short-file-ext 3 move
    ;

    \ Get the offset of a character in a raw long file name entry
    : lfn-char-offset ( index -- offset )
      dup 5 < if
        2 * 1+
      else
        dup 11 < if 5 - 2 * 14 + else 11 - 2 * 28 + then
      then
    ;

    \ Get a character of a raw long file name entry
    : lfn-char@ ( index raw -- c ) swap lfn-char-offset + unaligned-h@ ;

    \ Set a character of a raw long file name entry
    : lfn-char! ( c index raw -- ) swap lfn-char-offset + unaligned-h! ;

    \ Is a raw entry a long file name entry?
    : lfn-raw? ( raw -- lfn? ) 11 + c@ lfn-attributes = ;

    \ Is a raw entry deleted?
    : raw-deleted? ( raw -- deleted? ) c@ $E5 = ;

    \ Is a raw entry the end of a directory?
    : raw-end? ( raw -- end? ) c@ 0= ;

    \ Get the sequence number of a raw long file name entry
    : lfn-raw-seq ( raw -- seq ) c@ lfn-seq-mask and ;

    \ Is a raw long file name entry the last of its name?
    : lfn-raw-last? ( raw -- last? ) c@ lfn-last-flag and 0<> ;

    \ Get the short name checksum of a raw long file name entry
    : lfn-raw-checksum ( raw -- sum ) 13 + c@ ;

    \ Get the number of long file name entries needed for a name
    : lfn-entry-count ( c-addr u -- count )
      utf16-unit-count lfn-entry-chars 1- + lfn-entry-chars u/
    ;

    \ Read a raw directory entry into a cell-aligned buffer
    : raw-entry@ ( raw index cluster fs -- )
      <fat32-entry> [: { raw index cluster fs entry }
        entry index cluster fs entry@
        raw entry entry>buffer
      ;] with-object
    ;

    \ Write a raw directory entry from a cell-aligned buffer
    : raw-entry! ( raw index cluster fs -- )
      <fat32-entry> [: { raw index cluster fs entry }
        raw entry buffer>entry
        entry index cluster fs entry!
      ;] with-object
    ;

    \ Build a raw long file name entry with sequence number seq out of count
    : build-lfn-raw { addr bytes seq count sum raw -- }
      raw entry-size 0 fill
      seq seq count = if lfn-last-flag or then raw c!
      lfn-attributes raw 11 + c!
      sum raw 13 + c!
      addr bytes seq 1- lfn-entry-chars * utf16-skip { pending }
      to bytes to addr
      false { ended? }
      lfn-entry-chars 0 ?do
        bytes pending utf16-more? if
          addr bytes pending utf16-next i raw lfn-char!
          to pending to bytes to addr
        else
          ended? if $FFFF else 0 then i raw lfn-char!
          true to ended?
        then
      loop
    ;

    \ Does a raw long file name entry match its portion of a name?
    : lfn-slice-match? { raw addr bytes -- match? }
      addr bytes raw lfn-raw-seq 1- lfn-entry-chars * utf16-skip
      { pending }
      to bytes to addr
      0 { index }
      begin index lfn-entry-chars < while
        index raw lfn-char@ { disk-char }
        bytes pending utf16-more? if
          addr bytes pending utf16-next
          upcase-char disk-char upcase-char <> if
            drop 2drop false exit
          then
          to pending to bytes to addr
        else
          disk-char 0<> disk-char $FFFF <> and if false exit then
        then
        1 +to index
      repeat
      true
    ;

    \ Scan a directory for an entry by long or short name; scratch is a
    \ cell-aligned buffer of name-scratch-size bytes
    : scan-for-name
      { addr bytes index cluster fs scratch -- index cluster | -1 -1 }
      scratch entry-size + { short }
      addr bytes short name>short { short? }
      addr bytes lfn-entry-count { lfn-count }
      false 0 0 false { lfn-valid? next-seq sum match? }
      begin
        index cluster fs find-entry to cluster to index
        index -1 = if -1 -1 exit then
        scratch index cluster fs raw-entry@
        scratch raw-end? if -1 -1 exit then
        scratch raw-deleted? if
          false to lfn-valid?
        else
          scratch lfn-raw? if
            scratch lfn-raw-last? if
              true to lfn-valid?
              scratch lfn-raw-seq to next-seq
              scratch lfn-raw-checksum to sum
              next-seq lfn-count = to match?
            then
            lfn-valid? next-seq 0> and
            scratch lfn-raw-seq next-seq = and
            scratch lfn-raw-checksum sum = and if
              match? if scratch addr bytes lfn-slice-match? to match? then
              -1 +to next-seq
            else
              false to lfn-valid?
            then
          else
            scratch 11 + c@ $08 and 0= if
              lfn-valid? next-seq 0= and match? and if
                scratch short-checksum sum = if index cluster exit then
              then
              short? if
                scratch short-name-size short short-name-size
                equal-case-strings? if index cluster exit then
              then
            then
            false to lfn-valid?
          then
        then
        1 +to index
      again
    ;

    \ Find a directory entry by long or short name
    : find-name ( c-addr u cluster fs -- index cluster | -1 -1 )
      [:
        2over validate-name
        0 -rot name-scratch-size ['] scan-for-name with-aligned-allot
      ;] over with-fat32-lock
    ;

    \ Extend a directory so the entry at an index relative to a cluster exists
    : extend-dir-to { index cluster fs -- }
      begin index fs dir-cluster-entry-count@ >= while
        cluster 0 fs fat@ dup link-cluster? if
          cluster-link to cluster
        else
          drop cluster fs allocate-link-cluster to cluster
          cluster fs init-dir-cluster
        then
        fs dir-cluster-entry-count@ negate +to index
      repeat
    ;

    \ Mark a run of directory entries as deleted
    : mark-entries-deleted { count index cluster fs entry -- }
      entry init-blank-entry
      count 0 ?do entry index i + cluster fs entry! loop
    ;

    \ Claim a run of directory entries at the end of a directory and write a
    \ new end entry after it
    : claim-end-run { count index cluster fs entry -- index' cluster' }
      index count + cluster fs extend-dir-to
      count index cluster fs entry mark-entries-deleted
      entry init-end-entry
      entry index count + cluster fs entry!
      index cluster fs find-entry
    ;

    \ Scan a directory for a run of free directory entries
    : scan-for-free-run { count cluster fs entry -- index cluster }
      0 -1 -1 0 { index run-index run-cluster run-count }
      begin
        index cluster fs find-entry { found-index found-cluster }
        found-index -1 = if
          true
        else
          found-index to index found-cluster to cluster
          entry index cluster fs entry@
          entry entry-end?
        then
        if
          run-count 0= if index to run-index cluster to run-cluster then
          count run-index run-cluster fs entry claim-end-run exit
        then
        entry entry-deleted? if
          run-count 0= if index to run-index cluster to run-cluster then
          1 +to run-count
          run-count count = if run-index run-cluster exit then
        else
          0 to run-count
        then
        1 +to index
      again
    ;

    \ Allocate a run of contiguous directory entries; the entries are marked
    \ as deleted until they are written
    : allocate-entries ( count cluster fs -- index cluster )
      [: <fat32-entry> ['] scan-for-free-run with-object ;]
      over with-fat32-lock
    ;

    \ Should a name byte be left out of a short name alias?
    : alias-skip? ( c -- skip? )
      dup $20 = over [char] . = or swap $C0 and $80 = or
    ;

    \ Convert a name byte into a short name alias character
    : alias-char ( c -- c' )
      dup short-char? if upcase-char else drop [char] _ then
    ;

    \ Copy a portion of a name into a portion of a short name alias
    : copy-alias-portion { addr bytes dest dest-bytes -- }
      0 { count }
      begin bytes 0> count dest-bytes < and while
        addr c@ dup alias-skip? if
          drop
        else
          alias-char dest count + c! 1 +to count
        then
        1 +to addr -1 +to bytes
      repeat
    ;

    \ Find the index of the last dot in a string
    : last-dot-index { addr bytes -- index | -1 }
      -1 { last }
      bytes 0 ?do addr i + c@ [char] . = if i to last then loop
      last
    ;

    \ Convert a name into the basis of a short name alias, without a numeric
    \ tail
    : name>alias-basis { addr bytes short -- }
      short short-name-size $20 fill
      begin
        bytes 0> if addr c@ dup [char] . = swap $20 = or else false then
      while
        1 +to addr -1 +to bytes
      repeat
      addr bytes last-dot-index { dot }
      dot -1 = if
        addr bytes short 8 copy-alias-portion
      else
        addr dot short 8 copy-alias-portion
        addr dot + 1+ bytes dot - 1- short 8 + 3 copy-alias-portion
      then
      short c@ $20 = if [char] _ short c! then
    ;

    \ Get the number of decimal digits in a number
    : digit-count ( n -- count )
      1 begin swap 10 u/ dup 0> while swap 1+ repeat drop
    ;

    \ Get the length of the base of a short name
    : short-base-length ( short -- length ) 8 strip-end-spaces nip ;

    \ Get the length of the base of a short name alias kept before a numeric
    \ tail with a given number of digits
    : alias-keep-length ( digits short -- length )
      short-base-length 7 rot - min
    ;

    \ Set the numeric tail of a short name alias
    : alias-tail! { n short -- }
      n digit-count { digits }
      digits short alias-keep-length { keep }
      short keep + 8 keep - $20 fill
      [char] ~ short keep + c!
      digits 0 ?do
        n 10 umod [char] 0 + short keep + digits + i - c!
        n 10 u/ to n
      loop
    ;

    \ Get the numeric tail of a raw entry if its short name is an alias with
    \ the same basis as a short name, or 0 if it is not
    : matching-tail { raw short -- n }
      raw 8 + 3 short 8 + 3 equal-strings? not if 0 exit then
      raw short-base-length { length }
      length { tilde }
      begin
        tilde 0> if raw tilde 1- + c@ [char] ~ <> else false then
      while
        -1 +to tilde
      repeat
      tilde 2 < tilde length = or if 0 exit then
      tilde 0 { index n }
      begin index length < while
        raw index + c@ [char] 0 - dup 10 u< not if drop 0 exit then
        n 10 * + to n
        1 +to index
      repeat
      tilde 1- { prefix }
      prefix length tilde - short alias-keep-length <> if 0 exit then
      raw prefix short prefix equal-strings? if n else 0 then
    ;

    \ Scan a directory for the first unused numeric tail of a short name alias
    : scan-for-alias-tail { short cluster fs raw -- n }
      0 0 { index max-n }
      begin
        index cluster fs find-entry to cluster to index
        index -1 = if
          true
        else
          raw index cluster fs raw-entry@
          raw raw-end?
        then
        if max-n 1+ exit then
        raw raw-deleted? not raw lfn-raw? not and if
          raw short matching-tail max-n max to max-n
        then
        1 +to index
      again
    ;

    \ Give a short name alias a numeric tail which is unique in a directory
    : unique-alias! { short cluster fs -- }
      short cluster fs entry-size ['] scan-for-alias-tail with-aligned-allot
      { n }
      n max-alias-tail <= averts x-file-name-format
      n short alias-tail!
    ;

    \ Set the short name and case flags of a directory entry for a name,
    \ returning the number of long file name entries the name needs
    : prepare-entry-name { addr bytes entry cluster fs short -- lfn-count }
      addr bytes short name>short if
        addr bytes short-case-flags if
          entry nt-vfat-case c!
          short entry entry-short!
          0 exit
        then
        drop
      else
        addr bytes short name>alias-basis
        short cluster fs unique-alias!
      then
      0 entry nt-vfat-case c!
      short entry entry-short!
      addr bytes lfn-entry-count
    ;

    \ Write the long file name entries of a name, starting at a directory
    \ entry
    : write-lfn-entries { addr bytes sum count index cluster fs raw -- }
      count 0 ?do
        addr bytes count i - count sum raw build-lfn-raw
        raw index i + cluster fs raw-entry!
      loop
    ;

    \ Write a directory entry along with the long file name entries its name
    \ needs; scratch is a cell-aligned buffer of name-scratch-size bytes
    : write-named-entry
      { addr bytes entry cluster fs scratch -- index cluster }
      scratch entry-size + { short }
      addr bytes entry cluster fs short prepare-entry-name { lfn-count }
      lfn-count 1+ cluster fs allocate-entries { run-index run-cluster }
      lfn-count 0> if
        addr bytes short short-checksum lfn-count run-index run-cluster fs
        scratch write-lfn-entries
      then
      entry run-index lfn-count + run-cluster fs entry!
      run-index lfn-count + run-cluster fs find-entry
    ;

    \ Add an initialized directory entry to a directory under a name, returning
    \ the location of its short entry
    : create-named-entry ( c-addr u entry cluster fs -- index cluster )
      [: name-scratch-size ['] write-named-entry with-aligned-allot ;]
      over with-fat32-lock
    ;

    \ Set the creation and modification date/times of a directory entry to now
    : stamp-entry-now ( entry -- )
      date-time-size [: { entry date-time }
        date-time date-time@
        date-time entry create-date-time!
        date-time entry modify-date-time!
      ;] with-aligned-allot
    ;

    \ Initialize a directory entry apart from its name
    : init-unnamed-entry { file-size first-cluster attributes entry -- }
      first-cluster entry first-cluster!
      file-size entry entry-file-size !
      attributes entry file-attributes c!
      0 entry nt-vfat-case c!
      0 entry create-time-fine c!
      default-entry-date entry access-date h!
      entry stamp-entry-now
    ;

    \ Create a directory entry under a name, returning the location of its
    \ short entry
    : create-entry
      ( c-addr u file-size first-cluster attributes cluster fs -- index cluster )
      <fat32-entry> [: { cluster fs entry }
        entry init-unnamed-entry
        entry cluster fs create-named-entry
      ;] with-object
    ;

    \ Append the UTF-16 units of a raw long file name entry to a buffer as
    \ UTF-8; high is a high surrogate carried over from the previous entry or
    \ 0, and ok? is false if the name does not fit or is not valid UTF-16
    : append-lfn-chars { raw addr bytes used high -- used' high' ok? }
      0 { index }
      begin index lfn-entry-chars < while
        index raw lfn-char@ { c }
        c 0= c $FFFF = or if used high high 0= exit then
        high 0<> if
          c low-surrogate? not if used high false exit then
          high c surrogates>code to c
          0 to high
        else
          c low-surrogate? if used high false exit then
          c high-surrogate? if c to high then
        then
        high 0= if
          used c utf8-size + bytes > if used high false exit then
          c addr used + utf8!
          c utf8-size +to used
        then
        1 +to index
      repeat
      used high true
    ;

    \ Read the long file name of the short entry at an offset in a directory;
    \ found? is false if there is none or it does not fit in the buffer
    : read-long-name { addr bytes offset cluster fs raw -- bytes' found? }
      raw offset cluster fs raw-entry@
      raw short-checksum { sum }
      0 1 0 { used seq high }
      begin
        offset seq < if 0 false exit then
        raw offset seq - cluster fs raw-entry@
        raw lfn-raw? raw raw-deleted? not and
        raw lfn-raw-seq seq = and
        raw lfn-raw-checksum sum = and not if 0 false exit then
        raw addr bytes used high append-lfn-chars
        not if 2drop 0 false exit then
        to high to used
        raw lfn-raw-last? if used dup 0> high 0= and exit then
        1 +to seq
      again
    ;

    \ Apply the NT case flags of a directory entry to its short name
    : apply-case-flags { addr bytes entry -- }
      entry nt-vfat-case c@ { flags }
      addr bytes dot-index { dot }
      dot -1 = if bytes to dot then
      flags lower-base-flag and if addr dot downcase-string then
      flags lower-ext-flag and 0<> dot bytes < and if
        addr dot + 1+ bytes dot - 1- downcase-string
      then
    ;

    \ Get the name of the directory entry at an offset in a directory; this is
    \ its long file name if it has one which fits in the buffer, or else its
    \ short name; if the short name does not fit either a length of zero is
    \ returned
    : entry-name@ { addr bytes entry offset cluster fs -- addr bytes' }
      addr bytes offset cluster fs entry-size ['] read-long-name
      with-aligned-allot if addr swap exit then
      drop
      bytes 12 < if addr 0 exit then
      addr bytes entry file-name@ 2dup entry apply-case-flags
    ;

    \ Convert the location of a directory entry into its offset from the start
    \ of its directory
    : entry-offset { index cluster start-cluster fs -- offset }
      begin start-cluster cluster <> while
        fs dir-cluster-entry-count@ +to index
        start-cluster 0 fs fat@ cluster-link to start-cluster
      repeat
      index
    ;

    \ Read the directory entry with a given name along with its name as stored
    : read-named-entry
      { addr bytes name-addr name-bytes entry dir -- name-addr name-bytes' }
      dir dir-fs @ dir dir-start-cluster @ { fs start-cluster }
      addr bytes start-cluster fs lookup-entry { index cluster }
      entry index cluster fs entry@
      name-addr name-bytes entry
      index cluster start-cluster fs entry-offset start-cluster fs
      entry-name@
    ;

    \ Rename a directory entry; the new entries are written before the old
    \ ones are deleted so the file or directory is not lost on failure
    : rename-entry { new-addr new-bytes addr bytes dir entry -- }
      new-addr new-bytes validate-new-name
      addr bytes forbidden-dir? triggers x-forbidden-dir
      dir dir-fs @ dir dir-start-cluster @ { fs cluster }
      addr bytes cluster fs lookup-entry { old-index old-cluster }
      new-addr new-bytes cluster fs find-name { new-index new-cluster }
      new-index -1 =
      new-index old-index = new-cluster old-cluster = and or
      averts x-entry-already-exists
      entry old-index old-cluster fs entry@
      entry first-cluster@ fs
      entry entry-dir? if dir-open-count else file-open-count then
      0= averts x-open
      new-addr new-bytes entry cluster fs create-named-entry 2drop
      old-index old-cluster dir remove-lfn
      old-index old-cluster fs delete-entry
    ;

    \ Maximum directory depth followed when checking a move
    64 constant max-dir-depth

    \ Get the first cluster of a raw directory entry
    : raw-first-cluster ( raw -- cluster )
      dup 26 + h@ swap 20 + h@ 16 lshift or
    ;

    \ Set the first cluster of a raw directory entry
    : raw-first-cluster! ( cluster raw -- )
      2dup swap $FFFF and swap 26 + h! swap 16 rshift swap 20 + h!
    ;

    \ Get the start cluster of the parent of a directory, or -1 if it has no
    \ .. entry
    : parent-dir-cluster { cluster fs raw -- parent-cluster | -1 }
      s" .." cluster fs find-name { index entry-cluster }
      index -1 = if -1 exit then
      raw index entry-cluster fs raw-entry@
      raw raw-first-cluster dup 0= if drop fs root-dir-cluster @ then
    ;

    \ Is a directory another directory or contained within it? Directories
    \ are identified by their start clusters. A directory nested too deeply
    \ to check is treated as being contained.
    : dir-within? { cluster ancestor-cluster fs -- within? }
      0 { depth }
      begin depth max-dir-depth < while
        cluster ancestor-cluster = if true exit then
        cluster fs root-dir-cluster @ = if false exit then
        cluster fs entry-size ['] parent-dir-cluster with-aligned-allot
        to cluster
        cluster -1 = if false exit then
        1 +to depth
      repeat
      true
    ;

    \ Point the .. entry of a directory at a new parent directory
    : set-parent-dir { parent-cluster cluster fs raw -- }
      s" .." cluster fs lookup-entry { index entry-cluster }
      raw index entry-cluster fs raw-entry@
      parent-cluster fs root-dir-cluster @ = if 0 else parent-cluster then
      raw raw-first-cluster!
      raw index entry-cluster fs raw-entry!
    ;

    \ Move a directory entry to another directory under a new name; the new
    \ entries are written before the old ones are deleted so the file or
    \ directory is not lost on failure
    : move-dir-entry { new-addr new-bytes new-dir addr bytes dir entry -- }
      dir dir-fs @ { fs }
      new-dir dir-fs @ fs = averts x-different-fs
      dir dir-start-cluster @ new-dir dir-start-cluster @
      { cluster new-cluster }
      cluster new-cluster = if
        new-addr new-bytes addr bytes dir entry rename-entry exit
      then
      new-addr new-bytes validate-new-name
      addr bytes forbidden-dir? triggers x-forbidden-dir
      addr bytes cluster fs lookup-entry { old-index old-cluster }
      new-addr new-bytes new-cluster fs entry-exists?
      triggers x-entry-already-exists
      entry old-index old-cluster fs entry@
      entry first-cluster@ { start-cluster }
      start-cluster fs
      entry entry-dir? if dir-open-count else file-open-count then
      0= averts x-open
      entry entry-dir? if
        new-cluster start-cluster fs dir-within? triggers x-move-into-self
      then
      new-addr new-bytes entry new-cluster fs create-named-entry 2drop
      entry entry-dir? if
        new-cluster start-cluster fs entry-size ['] set-parent-dir
        with-aligned-allot
      then
      old-index old-cluster dir remove-lfn
      old-index old-cluster fs delete-entry
    ;

    \ Initialize the FAT32 layer
    : init-fat32 ( -- ) sector-scratchpad-lock init-lock ;

  end-module

  \ Set the current directory for the current task and all tasks which share a
  \ current directory with that task
  : change-dir ( dir -- ) current-dir-ref @ ! ;

  \ Set the current directory for the current task within an xt, restoring it
  \ afterwards even if an exception is raised
  : with-dir ( dir xt -- )
    current-dir-ref @ { saved-current-dir-ref }
    swap { W^ new-current-dir-var }
    new-current-dir-var [: current-dir-ref ! execute ;] try
    saved-current-dir-ref current-dir-ref !
    ?raise
  ;

  \ Implement master boot record class
  <mbr> begin-implement
    :noname ( mbr-device mbr -- )
      dup <object>->new
      mbr-device !
    ; define new

    :noname ( mbr -- )
      [: { mbr }
        sector-scratchpad sector-size 0 fill
        $AA55 sector-scratchpad $1FE + h!
        sector-scratchpad sector-size 0 mbr mbr-device @ block!
      ;] sector-scratchpad-lock with-lock
    ; define format-mbr
    
    :noname ( mbr -- valid? )
      [:
        >r sector-scratchpad sector-size 0 r> mbr-device @ block@
        sector-scratchpad $1FE + h@ $AA55 =
      ;] sector-scratchpad-lock with-lock
    ; define mbr-valid?
    
    :noname ( partition index mbr -- )
      over 0 >= 2 pick 4 < and averts x-out-of-range-partition
      [:
        >r sector-scratchpad $10 rot $10 * $1BE + 0 r> mbr-device @ block-part@
        sector-scratchpad $00 + c@ over partition-active !
        sector-scratchpad $04 + c@ over partition-type !
        sector-scratchpad $08 + @ over partition-first-sector !
        sector-scratchpad $0C + @ swap partition-sectors !
      ;] sector-scratchpad-lock with-lock
    ; define partition@
    
    :noname ( partition index mbr -- )
      over 0 >= 2 pick 4 < and averts x-out-of-range-partition
      [:
        sector-scratchpad $10 $00 fill
        2 pick partition-active @ sector-scratchpad $00 + c!
        2 pick partition-type @ sector-scratchpad $04 + c!
        2 pick partition-first-sector @ sector-scratchpad $08 + !
        rot partition-sectors @ sector-scratchpad $0C + !
        >r sector-scratchpad $10 rot $10 * $1BE + 0 r> mbr-device @ block-part!
      ;] sector-scratchpad-lock with-lock
    ; define partition!
    
  end-implement
  
  \ Implement partition class
  <partition> begin-implement
    :noname ( partition -- active? ) partition-active @ $80 >= ; define partition-active? 
  end-implement
  
  \ Implement FAT32 filesystem class
  <fat32-fs> begin-implement
    :noname ( partition device fs -- )
      dup <object>->new
      dup fat32-lock init-lock
      tuck fat32-device !
      0 over first-open-file !
      0 over last-open-file !
      0 over first-open-dir !
      0 over last-open-dir !
      tuck swap partition-first-sector @ swap first-sector !
      [:
        >r sector-scratchpad sector-size r@ first-sector @ r@ fat32-device @ block@
        sector-scratchpad $00B + unaligned-h@ 512 = averts x-sector-size-not-supported
        sector-scratchpad $00D + c@ r@ cluster-sectors !
        sector-scratchpad $00E + h@ r@ reserved-sectors !
        sector-scratchpad $010 + c@ r@ fat-count !
        sector-scratchpad $020 + @ r@ sector-count !
        sector-scratchpad $024 + @ r@ fat-sectors !
        sector-scratchpad $02A + h@ 0= averts x-fs-version-not-supported
        sector-scratchpad $02C + @ r@ root-dir-cluster !
        sector-scratchpad $030 + h@ r@ info-sector ! r>
      ;] sector-scratchpad-lock with-lock
      read-info-sector
    ; define new

    \ Destructor
    :noname ( fs -- )
      dup fat32-lock claim-lock
      dup first-open-file @ 0<> over first-open-dir @ 0<> or if
        fat32-lock release-lock
        ['] x-open ?raise
      then
      <object>->destroy
    ; define destroy

    \ Execute with the FAT32 lock acquired
    :noname ( xt fs -- ) fat32-lock with-lock ; define with-fat32-lock

    :noname ( dir fs -- )
      2dup swap <fat32-dir> swap init-object
      2dup swap dir-fs !
      root-dir-cluster @ over dir-start-cluster !
      false over dir-open !
      0 over dir-prev-open !
      0 over dir-next-open !
      -1 over dir-parent-cluster !
      -1 over dir-parent-index !
      0 over dir-offset !
      dup dir-start-cluster @ over dir-current-cluster !
      0 over dir-current-cluster-index !
      register-dir
    ; define root-dir@

    :noname ( dir fs -- )
      [: { dir self -- }
        current-dir-ref @ @ { current-dir }
        current-dir 0= if
          dir self root-dir@
        else
          current-dir dir-fs @ self <> if
            dir self root-dir@
          else
            dir current-dir clone-dir
          then
        then
      ;] over with-fat32-lock
    ; define current-dir@
    
    :noname ( c-addr u xt op-xt fs -- )
      <fat32-dir> class-size
      [: { dir }
        4 pick 4 pick root-path? if
          dir swap root-dir@
        else
          dir swap current-dir@
        then
        dir swap try
        dir close-dir
        dir destroy
        ?raise
      ;] with-aligned-allot
    ; define with-op-at-root-path
    
    :noname ( c-addr u xt fs -- ) ( xt: c-addr' u' dir -- )
      ['] with-path swap with-op-at-root-path
    ; define with-root-path

    :noname ( c-addr u fs -- exists? )
      <fat32-dir> class-size
      [: { dir }
        2 pick 2 pick root-path? if
          dir swap root-dir@
        else
          dir swap current-dir@
        then
        dir ['] path-exists? try
        dir close-dir
        dir destroy
        ?raise
      ;] with-aligned-allot
    ; define root-path-exists?
    
    :noname ( c-addr u xt fs -- ) ( xt: file -- )
      ['] with-create-file-at-path swap with-op-at-root-path
    ; define with-create-file-at-root-path
    
    :noname ( c-addr u xt fs -- ) ( xt: file -- )
      ['] with-open-file-at-path swap with-op-at-root-path
    ; define with-open-file-at-root-path

    :noname ( c-addr u xt fs -- ) ( xt: dir -- )
      ['] with-create-dir-at-path swap with-op-at-root-path
    ; define with-create-dir-at-root-path
    
    :noname ( c-addr u xt fs -- ) ( xt: dir -- )
      <fat32-dir> class-size
      [: { dir }
        2over root-path? if
          dir swap root-dir@
        else
          dir swap current-dir@
        then
        2 pick 2 pick root-or-empty? if
          -rot 2drop dir swap try
        else
          dir ['] with-open-dir-at-path try
        then
        dir close-dir
        dir destroy
        ?raise
      ;] with-aligned-allot
    ; define with-open-dir-at-root-path

    :noname ( fs -- ) fat32-device @ flush-blocks ; define flush
    
    :noname ( fs -- )
      [:
        >r sector-scratchpad sector-size r@ info-sector @ r@ first-sector @ + r@ fat32-device @ block@
        sector-scratchpad $000 + @ $41615252 = averts x-bad-info-sector
        sector-scratchpad $1E4 + @ $61417272 = averts x-bad-info-sector
        sector-scratchpad $1FC + @ $AA550000 = averts x-bad-info-sector
        sector-scratchpad $1E8 + @ r@ cluster-count@ min r@ free-cluster-count !
        sector-scratchpad $1EC + @ r> recent-allocated-cluster !
      ;] sector-scratchpad-lock with-lock
    ; define read-info-sector
    
    :noname ( fs -- )
      [:
        >r sector-scratchpad sector-size r@ info-sector @ r@ first-sector @ + r@ fat32-device @ block@
        r@ free-cluster-count @ sector-scratchpad $1E8 + !
        r@ recent-allocated-cluster @ sector-scratchpad $1EC + !
        sector-scratchpad sector-size r@ info-sector @ r@ first-sector @ + r> fat32-device @ block!
      ;] sector-scratchpad-lock with-lock
    ; define write-info-sector
    
    :noname ( cluster fat fs -- link )
      [:
        >r swap dup rot r@ cluster>fat-sector ( cluster sector )
        swap sector-size 4 / umod swap ( index sector )
        sector-scratchpad sector-size rot r> fat32-device @ block@ ( index )
        cells sector-scratchpad + @ 
      ;] sector-scratchpad-lock with-lock
    ; define fat@
    
    :noname ( link cluster fat fs -- )
      [:
        >r swap dup rot r@ cluster>fat-sector ( link cluster sector )
        swap sector-size 4 / umod swap ( link index sector )
        sector-scratchpad sector-size 2 pick r@ fat32-device @ block@ ( link index sector )
        -rot dup cells sector-scratchpad + @ ( sector link index old-link )
        $F0000000 and rot $0FFFFFFF and or ( sector index new-link )
        swap cells sector-scratchpad + ! ( sector )
        sector-scratchpad sector-size rot r> fat32-device @ block!
      ;] sector-scratchpad-lock with-lock
    ; define fat!
    
    :noname ( link cluster fs -- )
      dup fat-count @ 0 ?do 3dup i swap fat! loop 2drop drop
    ; define all-fat!
    
    :noname ( cluster fat fs -- sector )
      >r r@ first-sector @ r@ reserved-sectors @ +
      swap r> fat-sectors @ * + swap sector-size 4 / / +
    ; define cluster>fat-sector
    
    :noname ( cluster fs -- sector )
      >r
      r@ first-sector @
      r@ reserved-sectors @ +
      r@ fat-count @ r@ fat-sectors @ * +
      swap 2 - r> cluster-sectors @ * +
    ; define cluster>sector
    
    :noname ( offset cluster fs -- sector )
      cluster>sector swap sector-size / +
    ; define cluster-offset>sector
    
    :noname ( sector fs -- cluster )
      >r
      r@ first-sector @ -
      r@ reserved-sectors @ -
      r@ fat-count @ r@ fat-sectors @ * -
      r> cluster-sectors @ /
      2 +
    ; define sector>cluster
    
    :noname ( fs -- count )
      >r
      r@ sector-count @
      r@ reserved-sectors @ -
      r@ fat-count @ r@ fat-sectors @ * -
      r> fat-sectors @ sector-size * 4 / 2 - min
    ; define cluster-count@
    
    :noname ( fs -- cluster )
      [:
        >r r@ recent-allocated-cluster @
        dup -1 = if drop 2 else 1+ then
        r> dup cluster-count@ 2 + 2 pick ?do
          i over 0 swap fat@ free-cluster? if
            2drop i unloop exit
          then
        loop
        swap 2 ?do
          i over 0 swap fat@ free-cluster? if
            drop i unloop exit
          then
        loop
        drop ['] x-no-clusters-free ?raise
      ;] over with-fat32-lock
    ; define find-free-cluster
    
    :noname ( fs -- cluster )
      [:
        >r r@ read-info-sector
        r@ find-free-cluster
        end-cluster-mark over r@ all-fat!
        dup r@ recent-allocated-cluster !
        -1 r@ free-cluster-count +!
        r> write-info-sector
      ;] over with-fat32-lock
    ; define allocate-cluster
    
    :noname ( cluster fs -- cluster' )
      [:
        dup allocate-cluster ( cluster fs cluster' )
        dup >r -rot all-fat! r>
      ;] over with-fat32-lock
    ; define allocate-link-cluster
    
    :noname ( cluster fs -- )
      [:
        >r r@ read-info-sector
        free-cluster-mark swap r@ all-fat!
        1 r@ free-cluster-count +!
        r> write-info-sector
      ;] over with-fat32-lock
    ; define free-cluster
    
    :noname ( cluster fs -- )
      [:
        >r begin
          dup 0 r@ fat@
          swap r@ free-cluster
          dup link-cluster? if cluster-link false else drop true then
        until
        rdrop
      ;] over with-fat32-lock
    ; define free-cluster-chain
    
    :noname ( cluster fs -- )
      [:
        >r 0 r@ fat@
        dup link-cluster? if cluster-link r@ free-cluster-chain else drop then
        rdrop
      ;] over with-fat32-lock
    ; define free-cluster-tail
    
    :noname ( index cluster fs -- index cluster | -1 -1 )
      [: { index cluster fs }
        begin index fs dir-cluster-entry-count@ >= while
          fs dir-cluster-entry-count@ negate +to index
          cluster 0 fs fat@ dup link-cluster? if
            cluster-link to cluster
          else
            drop -1 -1 exit
          then
        repeat
        index cluster
      ;] over with-fat32-lock
    ; define find-entry 
    
    :noname ( entry index cluster fs -- )
      <fat32-entry> 4 pick init-object
      dup >r find-entry r>
      over -1 <> averts x-out-of-range-entry
      [:
        >r
        r@ cluster>sector
        over [ sector-size entry-size / ] literal u/ +
        sector-scratchpad sector-size rot r> fat32-device @ block@
        [ sector-size entry-size / ] literal umod entry-size *
        sector-scratchpad + swap buffer>entry
      ;] sector-scratchpad-lock with-lock
    ; define entry@
    
    :noname ( entry index cluster fs -- )
      dup >r find-entry r> ( entry index' cluster' fs )
      over -1 <> averts x-out-of-range-entry ( entry index' cluster' fs )
      [: ( entry index' cluster' fs )
        >r ( entry index' cluster' ) 
        r@ cluster>sector ( entry index' sector )
        over [ sector-size entry-size / ] literal u/ + r> swap dup >r swap >r ( entry index' sector' )
        sector-scratchpad sector-size rot r@ fat32-device @ block@ ( entry index' )
        [ sector-size entry-size / ] literal umod entry-size * ( entry offset )
        sector-scratchpad + swap entry>buffer ( )
        sector-scratchpad sector-size r> r> swap fat32-device @ block! ( )
      ;] sector-scratchpad-lock with-lock ( )
    ; define entry!
    
    :noname ( fs -- count )
      cluster-sectors @ [ sector-size entry-size / ] literal *
    ; define dir-cluster-entry-count@

    :noname ( c-addr u cluster fs -- index cluster )
      find-name over -1 <> averts x-entry-not-found
    ; define lookup-entry

    :noname ( c-addr u cluster fs -- exists? )
      find-name drop -1 <>
    ; define entry-exists?

    :noname ( cluster fs -- index cluster )
      [:
        0 -rot
        begin
          dup >r find-entry r>
          <fat32-entry> [: ( index cluster fs entry )
            dup 4 pick 4 pick 4 pick entry@
            dup short-file-name c@ $00 = if
              drop 3dup expand-dir true
            else
              short-file-name c@ $E5 = if
                true
              else
                rot 1+ -rot false
              then
            then
          ;] with-object
        until ( index cluster fs )
        <fat32-entry> [: ( index cluster fs entry )
          dup init-blank-entry ( index cluster fs entry )
          swap 2swap rot ( entry index cluster fs )
          2 pick 2 pick 2>r ( entry index cluster fs )
          entry! 2r> ( index cluster )
        ;] with-object
      ;] over with-fat32-lock
    ; define allocate-entry
    
    :noname ( index cluster fs -- )
      [:
        <fat32-entry> [:
          dup 4 pick 4 pick 4 pick entry@
          dup mark-entry-deleted
          3 pick 3 pick 3 pick entry!
          2drop drop
        ;] with-object
      ;] over with-fat32-lock
    ; define delete-entry
    
    :noname ( index cluster fs -- )
      [:
        rot 1+ over cluster-sectors @ sector-size * entry-size u/ umod -rot
        2 pick 0= if
          rot drop dup -rot allocate-link-cluster ( fs cluster )
          2dup swap init-dir-cluster ( fs cluster )
          <fat32-entry> [: ( fs cluster entry )
            dup init-end-entry -rot 0 -rot swap ( entry index cluster fs ) entry!
          ;] with-object
        else
          <fat32-entry> [:
            swap >r swap >r swap >r dup init-end-entry
            r> r> r> entry!
          ;] with-object
        then
      ;] over with-fat32-lock
    ; define expand-dir

    :noname ( cluster fs -- )
      [:
        [:
          <fat32-entry> [: { cluster fs entry }
            cluster fs cluster>sector { start-sector }
            entry init-end-entry
            [ sector-size entry-size u/ ] literal 0 ?do
              sector-scratchpad i entry-size * + entry entry>buffer
            loop
            fs cluster-sectors @ 0 ?do
              sector-scratchpad sector-size start-sector i +
              fs fat32-device @ block!
            loop
          ;] with-object
        ;] sector-scratchpad-lock with-lock
      ;] over with-fat32-lock
    ; define init-dir-cluster

    :noname ( index cluster fs -- )
      <fat32-entry> [:
        date-time-size [:
          { index cluster fs entry date-time }
          index -1 <> cluster -1 <> and if
            date-time date-time@
            entry index cluster fs entry@
            date-time entry modify-date-time!
            entry index cluster fs entry!
          then
        ;] with-aligned-allot
      ;] with-object
    ; define update-entry-date-time

    \ Get the open count for a file
    :noname ( start-cluster self -- count )
      [: { start-cluster self }
        0 { count }
        self first-open-file @ begin ?dup while
          dup file-start-cluster @ start-cluster = if
            1 +to count
          then
          file-next-open @
        repeat
        count
      ;] over with-fat32-lock
    ; define file-open-count

    \ Get the open count for a directory
    :noname ( start-cluster self -- count )
      [: { start-cluster self }
        0 { count }
        self first-open-dir @ begin ?dup while
          dup dir-start-cluster @ start-cluster = if
            1 +to count
          then
          dir-next-open @
        repeat
        count
      ;] over with-fat32-lock
    ; define dir-open-count

    \ Get whether any files or directories are open
    :noname ( fs -- open? )
      [: { fs }
        fs first-open-file @ 0<>
        fs last-open-file @ 0<> or
        fs first-open-dir @ 0<> or
        fs last-open-dir @ 0<> or
      ;] over with-fat32-lock
    ; define fs-open?
    
  end-implement
  
  \ Implement FAT32 file class
  <fat32-file> begin-implement
    
    :noname ( fs file -- )
      dup <object>->new
      tuck file-fs !
      false over file-open !
      0 over file-prev-open !
      0 over file-next-open !
      -1 over file-parent-index !
      -1 over file-parent-cluster !
      -1 over file-start-cluster !
      0 over file-offset !
      -1 over file-current-cluster !
      0 swap file-current-cluster-index !
    ; define new

    :noname ( self -- )
      [: { self }
        self file-open @ if self close-file then
        self <object>->destroy
      ;] over file-fs @ with-fat32-lock
    ; define destroy

    :noname { new-file self -- }
      self file-open @ averts x-not-open
      self file-fs @ <fat32-file> new-file init-object
      new-file register-file
      self file-parent-index @ new-file file-parent-index !
      self file-parent-cluster @ new-file file-parent-cluster !
      self file-start-cluster @ new-file file-start-cluster !
      self file-offset @ new-file file-offset !
      self file-current-cluster @ new-file file-current-cluster !
      self file-current-cluster-index @ new-file file-current-cluster-index !
    ; define clone-file
    
    :noname ( self -- )
      [: { self }
        self file-open @ averts x-not-open
        self file-prev-open @ ?dup if
          self file-next-open @ swap file-next-open !
        else
          self file-next-open @ self file-fs @ first-open-file !
        then
        self file-next-open @ ?dup if
          self file-prev-open @ swap file-prev-open !
        else
          self file-prev-open @ self file-fs @ last-open-file !
        then
        0 self file-prev-open !
        0 self file-next-open !
        false self file-open !
      ;] over file-fs @ with-fat32-lock
    ; define close-file
    
    :noname ( self -- )
      [: { self }
        self file-open @ not averts x-open
        self file-fs @ first-open-file @ ?dup if
        self over file-prev-open !
          self file-next-open !
        else
          self self file-fs @ last-open-file !
          0 self file-next-open !
        then
        self self file-fs @ first-open-file !
        0 self file-prev-open !
        true self file-open !
      ;] over file-fs @ with-fat32-lock
    ; define register-file
        
    :noname ( c-addr u file -- bytes )
      >r 0 ( c-addr u read-bytes )
      r@ file-open @ averts x-not-open
      begin ( c-addr u read-bytes )
        over 0<> if ( c-addr u read-bytes )
          -rot 2dup r@ read-file-sector ( read-bytes c-addr u part-bytes )
          dup 0<> if ( read-bytes c-addr u part-bytes )
            >r r@ - swap r@ + swap rot r> + false ( c-addr' u' read-bytes' )
          else
            2drop drop true ( read-bytes flag )
          then
        else
          nip nip true ( read-bytes flag )
        then
      until ( read-bytes )
      rdrop ( read-bytes )
    ; define read-file
    
    :noname ( c-addr u file -- bytes )
      >r 0 ( c-addr u write-bytes )
      r@ file-open @ averts x-not-open
      begin ( c-addr u write-bytes )
        over 0<> if ( c-addr u write-bytes )
          -rot 2dup r@ write-file-sector ( write-bytes c-addr u part-bytes )
          dup 0<> if ( write-bytes c-addr u part-bytes )
            >r r@ - swap r@ + swap rot r> + ( c-addr' u' write-bytes' )
            r@ expand-file ( c-addr' u' write-bytes' )
            false
          else
            2drop drop true ( write-bytes flag )
          then
        else
          nip nip true ( write-bytes flag )
        then
      until ( write-bytes )
      rdrop ( write-bytes )
    ; define write-file
    
    :noname ( file -- )
      >r ( )
      r@ file-open @ averts x-not-open
      r@ file-start-cluster @ r@ file-fs @ file-open-count 1 =
      averts x-shared-file
      r@ file-current-cluster @ r@ file-fs @ free-cluster-tail ( )
      r@ file-offset @ r@ file-size! ( )
      rdrop ( )
    ; define truncate-file
    
    :noname ( offset whence file -- )
      dup file-open @ averts x-not-open
      >r case
        seek-set of endof
        seek-cur of r@ file-offset @ + endof
        seek-end of r@ file-size@ + endof
      endcase
      r> do-seek-file
    ; define seek-file
    
    :noname ( file -- offset )
      dup file-open @ averts x-not-open
      file-offset @
    ; define tell-file

    :noname ( file -- fs ) file-fs @ ; define file-fs@

    :noname ( file -- open? ) file-open @ ; define file-open?
    
    :noname ( c-addr u parent-dir file -- )
      [:
        { addr bytes parent-dir self -- }
        self file-fs @ { fs }
        parent-dir dir-start-cluster @ { parent-cluster }
        addr bytes parent-cluster fs entry-exists?
        triggers x-entry-already-exists
        fs allocate-cluster { start-cluster }
        start-cluster self file-start-cluster !
        start-cluster self file-current-cluster !
        0 self file-offset !
        addr bytes 0 start-cluster 0 parent-cluster fs ['] create-entry try
        ?dup if start-cluster fs free-cluster-chain ?raise then
        self file-parent-cluster ! self file-parent-index !
        self register-file
      ;] over file-fs @ with-fat32-lock
    ; define do-create-file
    
    :noname ( c-addr u parent-dir file -- )
      [:
        dup { self }
        swap 2swap rot dir-start-cluster @ 3 pick file-fs @ lookup-entry ( file entry-index entry-cluster )
        2 pick file-parent-cluster ! ( file entry-index )
        2dup swap file-parent-index ! ( file entry-index )
        <fat32-entry> [: ( file entry-index entry )
          dup >r swap 2 pick dir-parent-cluster @ 3 pick dir-fs @ ( file entry entry-index entry-cluster fs )
          entry@
          r@ entry-file? averts x-entry-not-file
          r> first-cluster@ swap 2dup file-start-cluster ! file-current-cluster ! ( )
        ;] with-object
        self register-file
      ;] over file-fs @ with-fat32-lock
    ; define do-open-file
    
    :noname ( c-addr u file -- bytes )
      dup file-open @ averts x-not-open
      >r r@ current-file-sector@ ( c-addr u sector )
      sector-size r@ file-offset @ sector-size umod - ( c-addr u sector limit )
      r@ file-size@ r@ file-offset @ - min ( c-addr u sector limit )
      rot min ( c-addr sector u )
      r> over >r >r swap ( c-addr u sector )
      r@ file-offset @ sector-size umod swap ( c-addr u offset sector )
      r@ file-fs @ fat32-device @ block-part@ ( )
      r@ file-offset @ r> r> swap >r + ( new-offset )
      dup r@ file-offset @ - ( new-offset bytes-read )
      swap r@ file-offset ! ( bytes-read )
      r> advance-cluster ( bytes-read )
    ; define read-file-sector
    
    :noname ( c-addr u file -- bytes )
      dup file-open @ averts x-not-open
      >r r@ current-file-sector@ ( c-addr u sector )
      sector-size r@ file-offset @ sector-size umod - ( c-addr u sector limit )
      rot min ( c-addr sector u )
      r> over >r >r swap ( c-addr u sector )
      r@ file-offset @ sector-size umod swap ( c-addr u offset sector )
      r@ file-fs @ fat32-device @ block-part! ( )
      r@ file-offset @ r> r> swap >r + ( new-offset )
      r@ file-size@ ( new-offset file-size )
      over max r@ file-size! ( new-offset )
      dup r@ file-offset @ - ( new-offset bytes-written )
      swap r@ file-offset ! ( bytes-written )
      r> advance-cluster ( bytes-written )
    ; define write-file-sector
    
    :noname ( offset file -- )
      dup file-open @ averts x-not-open
      >r r@ file-size@ min 0 max dup r@ file-offset ! ( offset )
      0 r@ file-current-cluster-index ! ( offset )
      r@ file-start-cluster @ begin ( offset cluster )
        over sector-size r@ file-fs @ cluster-sectors @ * < if ( offset cluster )
          r> file-current-cluster ! drop true ( flag )
        else
          dup 0 r@ file-fs @ fat@ dup link-cluster? if ( offset cluster link )
            1 r@ file-current-cluster-index +! ( offset cluster link )
            nip cluster-link ( offset cluster' )
            swap sector-size r@ file-fs @ cluster-sectors @ * - swap false ( offset' cluster' flag )
          else
            drop r> file-current-cluster ! drop true ( flag )
          then
        then
      until
    ; define do-seek-file
    
    :noname ( file -- bytes )
      dup file-open @ averts x-not-open
      <fat32-entry> [: ( file entry )
        dup rot dup file-parent-index @ ( entry entry file index )
        swap dup file-parent-cluster @ ( entry entry index file cluster )
        swap file-fs @ ( entry entry index cluster fs )
        entry@ ( entry )
        entry-file-size @ ( bytes )
      ;] with-object
    ; define file-size@
    
    :noname ( bytes file -- )
      dup file-open @ averts x-not-open
      <fat32-entry> [:
        date-time-size [: >r ( bytes file entry )
          swap >r ( bytes entry )
          dup r@ file-parent-index @ ( bytes entry entry index )
          r@ file-parent-cluster @ ( bytes entry entry index cluster )
          r@ file-fs @ ( bytes entry entry index cluster fs )
          entry@ ( bytes entry )
          r> r> swap >r dup date-time@
          over modify-date-time!
          tuck entry-file-size ! ( entry )
          r@ file-parent-index @ ( entry index )
          r@ file-parent-cluster @ ( entry index cluster )
          r> file-fs @ ( entry index cluster fs )
          entry! ( )
        ;] with-aligned-allot
      ;] with-object
    ; define file-size!
    
    :noname ( file -- sector )
      dup file-open @ averts x-not-open
      >r r@ file-offset @
      r@ file-fs @ cluster-sectors @ sector-size * umod
      r@ file-current-cluster @
      r> file-fs @ cluster-offset>sector
    ; define current-file-sector@
    
    :noname ( file -- )
      dup file-open @ averts x-not-open
      >r
      r@ file-offset @ r@ file-size@ <= if
        r@ file-offset @ ( offset )
        r@ file-current-cluster-index @ 1+ ( offset index )
        r@ file-fs @ cluster-sectors @ sector-size * * = if ( )
          r@ file-current-cluster @ 0 r@ file-fs @ fat@ ( link )
          dup link-cluster? if ( link )
            cluster-link r@ file-current-cluster ! ( )
            1 r@ file-current-cluster-index +! ( )
          else ( link )
            drop ( )
          then
        then
      then
      rdrop
    ; define advance-cluster
    
    :noname ( file -- )
      dup file-open @ averts x-not-open
      >r
      r@ file-offset @ ( offset )
      r@ file-current-cluster-index @ 1+ ( offset index )
      r@ file-fs @ cluster-sectors @ sector-size * * = if ( )
        r@ file-current-cluster @ 0 r@ file-fs @ fat@ ( link )
        end-cluster? if ( )
          r@ file-current-cluster @ r@ file-fs @ allocate-link-cluster ( cluster )
          r@ file-current-cluster ! ( )
          1 r@ file-current-cluster-index +! ( )
        then
      then
      rdrop
    ; define expand-file
    
  end-implement
  
  \ Implement FAT32 directory class
  <fat32-dir> begin-implement

    :noname ( fs dir -- )
      dup <object>->new
      tuck dir-fs !
      false over dir-open !
      0 over dir-prev-open !
      0 over dir-next-open !
      -1 over dir-parent-index !
      -1 over dir-parent-cluster !
      -1 over dir-start-cluster !
      0 over dir-offset !
      -1 over dir-current-cluster !
      0 swap dir-current-cluster-index !
    ; define new

    :noname ( self -- )
      [: { self }
        self dir-open @ if self close-dir then
        self <object>->destroy
      ;] over dir-fs @ with-fat32-lock
    ; define destroy
    
    :noname { new-dir self -- }
      self dir-open @ averts x-not-open
      self dir-fs @ <fat32-dir> new-dir init-object
      new-dir register-dir
      self dir-parent-index @ new-dir dir-parent-index !
      self dir-parent-cluster @ new-dir dir-parent-cluster !
      self dir-start-cluster @ new-dir dir-start-cluster !
      self dir-offset @ new-dir dir-offset !
      self dir-current-cluster @ new-dir dir-current-cluster !
      self dir-current-cluster-index @ new-dir dir-current-cluster-index !
    ; define clone-dir

    :noname ( self -- )
      [: { self }
        self dir-open @ averts x-not-open
        self dir-prev-open @ ?dup if
          self dir-next-open @ swap dir-next-open !
        else
          self dir-next-open @ self dir-fs @ first-open-dir !
        then
        self dir-next-open @ ?dup if
          self dir-prev-open @ swap dir-prev-open !
        else
          self dir-prev-open @ self dir-fs @ last-open-dir !
        then
        0 self dir-prev-open !
        0 self dir-next-open !
        false self dir-open !
      ;] over dir-fs @ with-fat32-lock
    ; define close-dir
    
    :noname ( self -- )
      [: { self }
        self dir-open @ not averts x-open
        self dir-fs @ first-open-dir @ ?dup if
          self over dir-prev-open !
          self dir-next-open !
        else
          self self dir-fs @ last-open-dir !
          0 self dir-next-open !
        then
        self self dir-fs @ first-open-dir !
        0 self dir-prev-open !
        true self dir-open !
      ;] over dir-fs @ with-fat32-lock
    ; define register-dir
    
    :noname ( c-addr u xt dir -- ) ( xt: c-addr' u' dir' -- )
      dup dir-open @ averts x-not-open
      swap 2>r ( c-addr u )
      2dup validate-path ( c-addr' u' )
      strip-final-path-separator ( c-addr' u' )
      dup 0<> averts x-empty-path ( c-addr' u' )
      2dup find-path-separator ( c-addr' u' index )
      dup 0<> if
        dup -1 = if ( c-addr' u' index )
          drop 2r> execute ( )
        else
          2 pick over 2r> <fat32-dir> class-size [:
            dup { nested-dir }
            ( c-addr' u' index c-addr'' u'' dir xt dir' )
            -rot >r over >r open-dir ( c-addr' u' index )
            1+ tuck - -rot + swap 2r> swap ['] with-path try ( )
            nested-dir close-dir
            nested-dir destroy
            ?raise
          ;] with-aligned-allot
        then
      else ( c-addr' u' index )
        drop 1- swap 1+ swap 2r> swap with-path ( )
      then ( )
    ; define with-path

    :noname ( c-addr u dir -- exists? )
      dup dir-open @ averts x-not-open
      >r ( c-addr u )
      2dup validate-path ( c-addr' u' )
      strip-final-path-separator ( c-addr' u' )
      dup 0<> averts x-empty-path ( c-addr' u' )
      2dup find-path-separator ( c-addr' u' index )
      dup 0<> if
        dup -1 = if ( c-addr' u' index )
          drop r> exists? ( exists? )
        else
          2 pick over r> <fat32-dir> class-size [: ( c-addr' u' index c-addr'' u'' dir dir' )
            swap ( c-addr' u' index c-addr'' u'' dir' dir )
            2over 2 pick exists? if ( c-addr' u' index c-addr'' u'' dir' dir )
              over { dir }
              open-dir ( c-addr' u' index )
              1+ tuck - -rot + swap dir ['] path-exists? try
              dir close-dir
              dir destroy
              ?raise
            else
              2drop 2drop 2drop drop false ( exists? )
            then
          ;] with-aligned-allot
        then
      else ( c-addr' u' index )
        drop 1- swap 1+ swap r> path-exists? ( exists? )
      then ( exists? )
    ; define path-exists?

    :noname ( c-addr u xt dir -- ) ( xt: file -- )
      2swap rot
      [: ( xt c-addr u dir' )
        <fat32-file> class-size [: ( xt c-addr u dir' file )
          dup { file }
          swap create-file
          file swap try
          file close-file
          file destroy
          ?raise
        ;] with-aligned-allot
      ;] swap with-path
    ; define with-create-file-at-path

    :noname ( c-addr u xt dir -- ) ( xt: file -- )
      2swap rot
      [: ( xt c-addr u dir' )
        <fat32-file> class-size [: ( xt c-addr u dir' file )
          dup { file }
          swap open-file
          file swap try
          file close-file
          file destroy
          ?raise
        ;] with-aligned-allot
      ;] swap with-path
    ; define with-open-file-at-path

    :noname ( c-addr u xt dir -- ) ( xt: dir'' -- )
      2swap rot
      [: ( xt c-addr u dir' )
        <fat32-dir> class-size [: ( xt c-addr u dir' dir'' )
          dup { dir }
          swap create-dir
          dir swap try
          dir close-dir
          dir destroy
          ?raise
        ;] with-aligned-allot
      ;] swap with-path
    ; define with-create-dir-at-path

    :noname ( c-addr u xt dir -- ) ( xt: dir'' -- )
      2swap rot
      [: ( xt c-addr u dir' )
        <fat32-dir> class-size [: ( xt c-addr u dir' dir'' )
          dup { dir }
          swap open-dir
          dir swap try
          dir close-dir
          dir destroy
          ?raise
        ;] with-aligned-allot
      ;] swap with-path
    ; define with-open-dir-at-path

    :noname { entry dir -- entry-read? }
      dir dir-open @ averts x-not-open
      dir dir-fs @ { fs }
      begin
        dir dir-offset @ dir dir-current-cluster-index @ 1+
        fs dir-cluster-entry-count@ * < if
          entry dir dir-offset @ fs dir-cluster-entry-count@ umod
          dir dir-current-cluster @ fs entry@
          entry entry-end? if
            false true
          else
            1 dir dir-offset +!
            entry entry-deleted? not if
              entry entry-file? entry entry-dir? or if
                true true
              else
                false
              then
            else
              false
            then
          then
        else
          dir dir-current-cluster @ 0 fs fat@ dup link-cluster? if
            cluster-link dir dir-current-cluster !
            1 dir dir-current-cluster-index +!
            false
          else
            false true
          then
        then
      until
    ; define read-dir 

    :noname ( c-addr u entry dir -- c-addr u' entry-read? )
      [:
        { addr bytes entry dir -- addr bytes' entry-read? }
        entry dir read-dir if
          addr bytes entry dir dir-offset @ 1- dir dir-start-cluster @
          dir dir-fs @ entry-name@ true
        else
          addr 0 false
        then
      ;] over dir-fs @ with-fat32-lock
    ; define read-dir-name

    :noname ( c-addr u name-addr name-u entry dir -- name-addr name-u' )
      dup dir-open @ averts x-not-open
      ['] read-named-entry over dir-fs @ with-fat32-lock
    ; define lookup-dir-entry
    
    :noname ( c-addr u new-file dir -- )
      dup dir-open @ averts x-not-open
      dup >r
      3 pick 3 pick validate-new-name
      dup dir-fs @ 2 pick <fat32-file> swap init-object
      swap dup >r ['] do-create-file try ?dup if
        r> destroy rdrop ?raise
      else
        rdrop
      then
      r> update-dir-date-time
    ; define create-file
    
    :noname ( c-addr u opened-file dir -- )
      dup dir-open @ averts x-not-open
      3 pick 3 pick validate-name
      dup dir-fs @ 2 pick <fat32-file> swap init-object
      swap dup >r ['] do-open-file try ?dup if
        r> destroy ?raise
      else
        rdrop
      then
    ; define open-file
        
    :noname ( c-addr u dir -- )
      dup dir-open @ averts x-not-open
      dup >r
      -rot 2 pick dir-start-cluster @ 3 pick dir-fs @ dup >r lookup-entry r> -rot ( dir fs entry-index entry-cluster )
      <fat32-entry> [: ( dir fs entry-index entry-cluster entry )
        dup 3 pick 3 pick 6 pick entry@ ( dir fs entry-index entry-cluster entry )
        dup entry-file? averts x-entry-not-file ( dir fs entry-index entry-cluster entry )
        dup first-cluster@ 4 pick file-open-count 0= averts x-open
        2 pick 2 pick 6 pick remove-lfn  ( dir fs entry-index entry-cluster entry )
        dup first-cluster@ 4 pick free-cluster-chain ( dir fs entry-index entry-cluster entry )
        dup mark-entry-deleted ( dir fs entry-index entry-cluster entry )
        rot rot 3 roll entry! ( dir )
        drop
      ;] with-object
      r> update-dir-date-time
    ; define remove-file
    
    :noname ( c-addr u new-dir dir -- )
      dup dir-open @ averts x-not-open
      dup >r
      3 pick 3 pick validate-new-name
      dup dir-fs @ 2 pick <fat32-dir> swap init-object
      swap dup >r ['] do-create-dir try ?dup if
        r> destroy rdrop ?raise
      else
        rdrop
      then
      r> update-dir-date-time
    ; define create-dir
        
    :noname ( c-addr u opened-dir dir -- )
      dup dir-open @ averts x-not-open
      3 pick 3 pick validate-name
      dup dir-fs @ 2 pick <fat32-dir> swap init-object
      swap dup >r ['] do-open-dir try ?dup if
        r> destroy ?raise
      else
        rdrop
      then
    ; define open-dir
        
    :noname ( c-addr u dir -- )
      dup dir-open @ averts x-not-open
      dup >r
      3dup <fat32-dir> class-size [: ( c-addr u dir c-addr u dir dir' )
        dup >r swap open-dir r> ( c-addr u dir dir' )
        dup { dir }
        [: dir-empty? averts x-dir-is-not-empty ;] try
        dir close-dir
        dir destroy
        ?raise
      ;] with-aligned-allot
      -rot 2 pick dir-start-cluster @ 3 pick dir-fs @ dup >r lookup-entry r> -rot ( dir fs entry-index entry-cluster )
      <fat32-entry> [: ( dir fs entry-index entry-cluster entry )
        dup 3 pick 3 pick 6 pick entry@ ( dir fs entry-index entry-cluster entry )
        dup entry-dir? averts x-entry-not-dir ( dir fs entry-index entry-cluster entry )
        dup first-cluster@ 4 pick dir-open-count 0= averts x-open
        2 pick 2 pick 6 pick remove-lfn  ( dir fs entry-index entry-cluster entry )
        dup first-cluster@ 4 pick free-cluster-chain ( dir fs entry-index entry-cluster entry )
        dup mark-entry-deleted ( dir fs entry-index entry-cluster entry )
        rot rot 3 roll entry! ( dir )
        drop
      ;] with-object
      r> update-dir-date-time
    ; define remove-dir

    :noname ( entry-index entry-cluster dir -- )
      <fat32-entry> [: { target-index target-cluster dir entry }
        0 dir dir-start-cluster @ { cur-index cur-cluster }
        false -1 -1 { found-lfn? lfn-index lfn-cluster }
        begin
          cur-index target-index <> cur-cluster target-cluster <> or
          cur-index -1 <> and cur-cluster -1 <> and
        while
          entry cur-index cur-cluster dir dir-fs @ entry@
          entry entry-lfn? if
            entry entry-lfn-end? if
              true to found-lfn?
              cur-index to lfn-index cur-cluster to lfn-cluster
            then
          else
            false to found-lfn? -1 to lfn-index -1 to lfn-cluster
          then
          1 +to cur-index
          cur-index cur-cluster dir dir-fs @ find-entry
          to cur-cluster to cur-index
        repeat
        found-lfn? if
          begin
            lfn-index target-index <> lfn-cluster target-cluster <> or
            lfn-index -1 <> and lfn-cluster -1 <> and
          while
            entry lfn-index lfn-cluster dir dir-fs @ entry@
            entry entry-lfn? if
              lfn-index lfn-cluster dir dir-fs @ delete-entry
            then
            1 +to lfn-index
            lfn-index lfn-cluster dir dir-fs @ find-entry
            to lfn-cluster to lfn-index
          repeat
        then
      ;] with-object
    ; define remove-lfn
    
    :noname ( new-c-addr new-u c-addr u dir -- )
      dup dir-open @ averts x-not-open
      dup >r
      [: <fat32-entry> ['] rename-entry with-object ;]
      over dir-fs @ with-fat32-lock
      r> update-dir-date-time
    ; define rename

    :noname ( new-c-addr new-u new-dir c-addr u dir -- )
      dup dir-open @ averts x-not-open
      3 pick dir-open @ averts x-not-open
      dup >r 3 pick >r
      [: <fat32-entry> ['] move-dir-entry with-object ;]
      over dir-fs @ with-fat32-lock
      r> update-dir-date-time
      r> update-dir-date-time
    ; define move-entry
    
    :noname ( dir -- empty? )
      dup dir-open @ averts x-not-open
      <fat32-entry> [: ( dir entry )
        swap 0 swap dup dir-start-cluster @ swap dir-fs @ begin ( entry index cluster fs )
          dup >r find-entry r> ( entry index cluster fs )
          over -1 = if 2dup 2dup true exit then ( entry index cluster fs )
          2over 2over entry@ ( entry index cluster fs )
          3 pick short-file-name c@ dup $00 = if drop 2drop 2drop true exit then ( entry index cluster fs c )
          $E5 <> if ( name entry index cluster fs )
            s" .       " 5 pick short-file-name 8 equal-case-strings?
            s" ..      " 6 pick short-file-name 8 equal-case-strings? or
            s"    " 6 pick short-file-ext 3 equal-case-strings? and
            4 pick entry-file? not 5 pick entry-dir? not and or
            not if 2drop 2drop false exit then
          then
          rot 1+ -rot
        again
      ;] with-object
    ; define dir-empty?

    :noname ( c-addr u dir -- exists? )
      dup dir-open @ averts x-not-open
      dup dir-start-cluster @ swap dir-fs @ entry-exists?
    ; define exists?

    :noname ( c-addr u dir -- file? )
      dup dir-open @ averts x-not-open
      <fat32-entry> [: ( c-addr u dir entry )
        2swap 3 pick dir-start-cluster @ 4 pick dir-fs @ lookup-entry
        ( dir entry index cluster )
        2 pick >r 3 roll dir-fs @ entry@ r> ( entry )
        entry-file?
      ;] with-object
    ; define file?
    
    :noname ( c-addr u dir -- dir? )
      dup dir-open @ averts x-not-open
      <fat32-entry> [: ( c-addr u dir entry )
        2swap 3 pick dir-start-cluster @ 4 pick dir-fs @ lookup-entry
        ( dir entry index cluster )
        2 pick >r 3 roll dir-fs @ entry@ r> ( entry )
        entry-dir?
      ;] with-object
    ; define dir?

    :noname ( dir -- fs ) dir-fs @ ; define dir-fs@

    :noname ( dir -- open? ) dir-open @ ; define dir-open?
    
    :noname { addr bytes parent-dir self -- }
      self dir-fs @ { fs }
      fs allocate-cluster { start-cluster }
      start-cluster fs init-dir-cluster
      start-cluster self dir-start-cluster !
      addr bytes 0 start-cluster dir-attribute
      parent-dir dir-start-cluster @ fs ['] create-entry try
      ?dup if start-cluster fs free-cluster-chain ?raise then
      self dir-parent-cluster ! self dir-parent-index !
      self register-dir
    ; define do-create-dir-raw
    
    :noname ( c-addr u parent-dir dir -- )
      [:
        3 pick 3 pick 3 pick dir-start-cluster @ 4 pick dir-fs @ entry-exists?
        triggers x-entry-already-exists
        2dup 2>r do-create-dir-raw 2r> ( parent-dir dir -- )
        dup do-create-dot-entry
        do-create-dot-dot-entry
      ;] over dir-fs @ with-fat32-lock
    ; define do-create-dir
    
    \ Create . directory entry
    :noname ( dir -- )
      dup dir-open @ averts x-not-open
      dup dir-start-cluster @ over dir-fs @ allocate-entry ( dir child-index child-cluster )
      <fat32-entry> [: ( dir child-index child-cluster entry )
        3 pick dir-start-cluster @ swap ( dir child-index child-cluster start-cluster entry )
        s" ." rot ( dir child-index child-cluster start-cluster c-addr u entry )
        dup >r init-dir-entry r> ( dir child-index child-cluster entry )
        -rot 3 roll dir-fs @ entry! ( )
      ;] with-object
    ; define do-create-dot-entry
    
    \ Create .. directory entry
    :noname ( parent-dir dir -- )
      dup dir-open @ averts x-not-open
      dup dir-start-cluster @ over dir-fs @ allocate-entry ( parent-dir dir child-index child-cluster )
      <fat32-entry> [: ( parent-dir dir child-index child-cluster entry )
        4 roll dir-start-cluster @
        4 pick dir-fs @ root-dir-cluster @ over = if drop 0 then
        swap ( dir child-index child-cluster start-cluster entry )
        s" .." rot ( dir child-index child-cluster start-cluster c-addr u entry )
        dup >r init-dir-entry r> ( dir child-index child-cluster entry )
        -rot 3 roll dir-fs @ entry! ( )
      ;] with-object
    ; define do-create-dot-dot-entry
    
    :noname ( c-addr u parent-dir dir -- )
      [:
        dup { self }
        swap 2swap rot dir-start-cluster @ 3 pick dir-fs @ lookup-entry ( dir entry-index entry-cluster )
        2 pick dir-parent-cluster ! ( dir entry-index )
        2dup swap dir-parent-index ! ( dir entry-index )
        <fat32-entry> [: ( dir entry-index entry )
          dup >r swap 2 pick dir-parent-cluster @ 3 pick dir-fs @ ( dir entry entry-index entry-cluster fs )
          entry@
          r@ entry-dir? averts x-entry-not-dir
          r> first-cluster@
          dup 0= if drop dup dir-fs @ root-dir-cluster @ then
          swap 2dup dir-start-cluster ! dir-current-cluster ! ( )
        ;] with-object
        self register-dir
      ;] over dir-fs @ with-fat32-lock
    ; define do-open-dir

    :noname { dir -- }
      dir dir-open @ averts x-not-open
      dir dir-parent-index @ dir dir-parent-cluster @ dir dir-fs @
      update-entry-date-time
    ; define update-dir-date-time
    
  end-implement
  
  \ Implement FAT32 directory entry class
  <fat32-entry> begin-implement

    :noname ( addr entry -- )
      2dup swap 0 + swap short-file-name 8 move
      2dup swap 8 + swap short-file-ext 3 move
      2dup swap 11 + c@ swap file-attributes c!
      2dup swap 12 + c@ swap nt-vfat-case c!
      2dup swap 13 + c@ swap create-time-fine c!
      2dup swap 14 + h@ swap create-time-coarse h!
      2dup swap 16 + h@ swap create-date h!
      2dup swap 18 + h@ swap access-date h!
      2dup swap 20 + h@ swap first-cluster-high h!
      2dup swap 22 + h@ swap modify-time-coarse h!
      2dup swap 24 + h@ swap modify-date h!
      2dup swap 26 + h@ swap first-cluster-low h!
      swap 28 + @ swap entry-file-size !
    ; define buffer>entry
    
    :noname ( addr entry -- )
      2dup short-file-name swap 0 + 8 move
      2dup short-file-ext swap 8 + 3 move
      2dup file-attributes c@ swap 11 + c!
      2dup nt-vfat-case c@ swap 12 + c!
      2dup create-time-fine c@ swap 13 + c!
      2dup create-time-coarse h@ swap 14 + h!
      2dup create-date h@ swap 16 + h!
      2dup access-date h@ swap 18 + h!
      2dup first-cluster-high h@ swap 20 + h!
      2dup modify-time-coarse h@ swap 22 + h!
      2dup modify-date h@ swap 24 + h!
      2dup first-cluster-low h@ swap 26 + h!
      entry-file-size @ swap 28 + !
    ; define entry>buffer
    
    :noname ( entry -- )
      >r
      $E5 r@ short-file-name  c!
      r@ short-file-name 1+ 7 $20 fill
      r@ short-file-ext 3 $20 fill
      0 r@ file-attributes c!
      0 r@ first-cluster!
      0 r@ entry-file-size !
      0 r@ nt-vfat-case c!
      0 r@ create-time-fine c!
      0 r@ create-time-coarse h!
      [ 0 9 lshift 1 5 lshift or 1 0 lshift or ] literal r@ create-date h!
      [ 0 9 lshift 1 5 lshift or 1 0 lshift or ] literal r@ access-date h!
      0 r@ modify-time-coarse h!
      [ 0 9 lshift 1 5 lshift or 1 0 lshift or ] literal r> modify-date h!
    ; define init-blank-entry
    
    :noname ( file-size first-cluster c-addr u entry -- )
      dup >r file-name!
      r@ first-cluster!
      r@ entry-file-size !
      0 r@ file-attributes c!
      0 r@ nt-vfat-case c!
      [ 0 9 lshift 1 5 lshift or 1 0 lshift or ] literal r@ access-date h!
      r> date-time-size [: swap tuck { date-time entry }
        date-time date-time@
        date-time entry create-date-time!
        date-time entry modify-date-time!
      ;] with-aligned-allot
      drop
    ; define init-file-entry

    :noname ( first-cluster c-addr u entry -- )
      dup >r dir-name!
      r@ first-cluster!
      0 r@ entry-file-size !
      $10 r@ file-attributes c!
      0 r@ nt-vfat-case c!
      [ 0 9 lshift 1 5 lshift or 1 0 lshift or ] literal r@ access-date h!
      r> date-time-size [: swap tuck { date-time entry }
        date-time date-time@
        date-time entry create-date-time!
        date-time entry modify-date-time!
      ;] with-aligned-allot
      drop
    ; define init-dir-entry
    
    :noname ( entry -- )
      dup short-file-name 8 0 fill
      dup short-file-ext 3 0 fill
      0 over file-attributes c!
      0 over nt-vfat-case c!
      0 over create-time-fine c!
      0 over create-time-coarse h!
      0 over create-date h!
      0 over access-date h!
      0 over first-cluster-high h!
      0 over modify-time-coarse h!
      0 over modify-date h!
      0 over first-cluster-low h!
      0 swap entry-file-size !
    ; define init-end-entry
    
    :noname ( entry -- ) $E5 swap short-file-name c! ; define mark-entry-deleted
    
    :noname ( entry -- deleted? ) short-file-name c@ $E5 = ; define entry-deleted?
    
    :noname ( entry -- end? ) short-file-name c@ $00 = ; define entry-end?
    
    :noname ( entry -- file? ) file-attributes c@ $58 and 0= ; define entry-file?
    
    :noname ( entry -- dir? ) file-attributes c@ $10 and 0<> ; define entry-dir?

    :noname ( entry -- lfn? ) file-attributes c@ $0F = ; define entry-lfn?

    :noname ( entry -- seq )
      short-file-name c@ dup $E5 = if drop -1 else $1F and then
    ; define entry-lfn-seq@

    :noname ( entry -- end? )
      short-file-name c@ dup $E5 = if drop false else $40 and 0<> then
    ; define entry-lfn-end?
    
    :noname ( entry -- cluster )
      dup first-cluster-low h@ swap first-cluster-high h@ 16 lshift or
    ; define first-cluster@
    
    :noname ( cluster entry -- )
      2dup swap $FFFF and swap first-cluster-low h!
      swap 16 rshift swap first-cluster-high h!
    ; define first-cluster!
    
    :noname ( c-addr u entry -- )
      -rot 2dup validate-file-name ( c-addr u entry )
      [: ( entry c-addr' u' )
        rot >r ( c-addr' u' )
        r@ short-file-name 8 $20 fill ( c-addr' u' )
        r@ short-file-ext 3 $20 fill ( c-addr' u' )
        2dup dot-index ( c-addr' u' index )
        2 pick r@ short-file-name 2 pick move ( c-addr' u' index )
        1+ rot over + -rot r@ short-file-ext -rot - move ( )
        r@ short-file-name c@ $E5 = if
          $05 r@ short-file-name c!
        then
        rdrop
      ;] upcase-string
    ; define file-name!
    
    :noname ( c-addr u entry -- )
      -rot 2dup validate-dir-name ( c-addr u entry )
      [: ( entry c-addr' u' )
        rot >r ( c-addr' u' )
        r@ short-file-name 8 $20 fill ( c-addr' u' )
        r@ short-file-ext 3 $20 fill ( c-addr' u' )
        r@ short-file-name swap move ( )
        r@ short-file-name c@ $E5 = if
          $05 r@ short-file-name c!
        then
        rdrop
      ;] upcase-string
    ; define dir-name!
        
    :noname { addr bytes entry -- addr bytes' }
      entry entry-file? entry entry-dir? or not if addr 0 exit then
      entry short-file-name 8 strip-end-spaces addr bytes >string
      entry short-file-ext 3 strip-end-spaces dup 0> if
        2>r s" ." 2swap >string 2r> 2swap >string
      else
        2drop
      then
      nip bytes swap - addr swap
      dup 0> if addr c@ $05 = if $E5 addr c! then then
    ; define file-name@

    :noname { date-time entry -- }
      date-time rtc-internal::validate-date-time-not-current
      date-time date-time-year @ 1980 < if
        0 9 lshift 1 5 lshift or 1 or entry create-date h!
      else
        date-time date-time-year @ 1980 - $7F and 9 lshift
        date-time date-time-month c@ 5 lshift or
        date-time date-time-day c@ or entry create-date h!
      then
      date-time date-time-hour c@ 11 lshift
      date-time date-time-minute c@ 5 lshift or
      date-time date-time-second c@ 2 / or entry create-time-coarse h!
      date-time date-time-second c@ 2 umod 100 * entry create-time-fine c!
    ; define create-date-time!

    :noname { date-time entry -- }
      date-time entry [: { date-time entry }
        entry create-date h@ { date-field }
        date-field 9 rshift 1980 + date-time date-time-year !
        date-field 5 rshift $F and date-time date-time-month c!
        date-field $1F and date-time date-time-day c!
        entry create-time-coarse h@ { time-field }
        time-field 11 rshift date-time date-time-hour c!
        time-field 5 rshift $3F and date-time date-time-minute c!
        time-field $1F and 2 *
        entry create-time-fine c@ 100 / + date-time date-time-second c!
        0 date-time date-time-msec h!
        date-time update-dotw
      ;] try dup ['] x-invalid-date-time = if
        drop 2drop date-time set-default-date-time 0
      then
      ?raise
    ; define create-date-time@

    :noname { date-time entry -- }
      date-time rtc-internal::validate-date-time-not-current
      date-time date-time-year @ 1980 < if
        0 9 lshift 1 5 lshift or 1 or entry modify-date h!
      else
        date-time date-time-year @ 1980 - $7F and 9 lshift
        date-time date-time-month c@ 5 lshift or
        date-time date-time-day c@ or entry modify-date h!
      then
      date-time date-time-hour c@ 11 lshift
      date-time date-time-minute c@ 5 lshift or
      date-time date-time-second c@ 2 / or entry modify-time-coarse h!
    ; define modify-date-time!

    :noname { date-time entry -- }
      date-time entry [: { date-time entry }
        entry modify-date h@ { date-field }
        date-field 9 rshift 1980 + date-time date-time-year !
        date-field 5 rshift $F and date-time date-time-month c!
        date-field $1F and date-time date-time-day c!
        entry modify-time-coarse h@ { time-field }
        time-field 11 rshift date-time date-time-hour c!
        time-field 5 rshift $3F and date-time date-time-minute c!
        time-field $1F and 2 * date-time date-time-second c!
        0 date-time date-time-msec h!
        date-time update-dotw
      ;] try dup ['] x-invalid-date-time = if
        drop 2drop date-time set-default-date-time 0
      then
      ?raise
    ; define modify-date-time@
    
  end-implement

  continue-module fat32-internal

    \ Console buffer size
    512 constant console-buffer-size

    \ Data associated with file output
    begin-structure file-output-size
      closure-size +field file-emit
      closure-size +field file-flush-console
      closure-size +field file-type
      lock-size +field file-output-lock
      <fat32-file> class-size +field file-output-file
      field: file-output-fill-size
      console-buffer-size cell align +field file-output-buffer
    end-structure

    \ Data associated with file input
    begin-structure file-input-size
      closure-size +field file-key
      closure-size +field file-key?
      closure-size +field file-accept-raw
      lock-size +field file-input-lock
      <fat32-file> class-size +field file-input-file
      field: file-input-offset
      field: file-input-fill-size
      console-buffer-size cell align +field file-input-buffer
    end-structure

    \ Forcibly write a file
    : do-write-file { file-output -- }
      file-output file-output-buffer { addr }
      file-output file-output-fill-size @ { bytes }
      begin bytes 0> while
        addr bytes file-output file-output-file write-file
        dup +to addr negate +to bytes
      repeat
      0 file-output file-output-fill-size !
    ;

    \ Do file EMIT
    : do-file-emit ( c file-output -- )
      [: { c file-output }
        c file-output file-output-buffer
        file-output file-output-fill-size @ + c!
        1 file-output file-output-fill-size +!
        file-output file-output-fill-size @ console-buffer-size = if
          file-output do-write-file
        then
      ;] over file-output-lock with-lock
    ;

    \ Do file FLUSH-CONSOLE
    : do-file-flush-console ( file-output -- )
      [: { file-output }
        file-output do-write-file
        file-output file-output-file file-fs@ flush
      ;] over file-output-lock with-lock
    ;
    
    \ Do file TYPE
    : do-file-type ( addr bytes file-output -- )
      [: { addr bytes file-output }
        begin
          file-output file-output-fill-size @ { fill-size }
          console-buffer-size fill-size - bytes min { bytes' }
          addr file-output file-output-buffer fill-size + bytes' move
          bytes' file-output file-output-fill-size +!
          bytes' dup +to addr negate +to bytes
          file-output file-output-fill-size @ console-buffer-size = if
            file-output do-write-file
          then
          bytes 0=
        until
      ;] over file-output-lock with-lock
    ;
    
    \ Initialize file output
    : init-file-output { file file-output -- }
      file-output file-output-lock init-lock
      file-output file-output-file file clone-file
      0 file-output file-output-fill-size
      file-output dup file-emit ['] do-file-emit bind
      file-output dup file-flush-console ['] do-file-flush-console bind
      file-output dup file-type ['] do-file-type bind
    ;

    \ Do file KEY
    : do-file-key ( file-input -- c )
      [: { file-input }
        begin
          file-input file-input-offset @ { offset }
          offset file-input file-input-fill-size @ < if
            file-input file-input-buffer offset + c@
            1 file-input file-input-offset +!
            true
          else
            0 file-input file-input-offset !
            file-input file-input-buffer console-buffer-size
            file-input file-input-file read-file
            dup file-input file-input-fill-size !
            0= if 0 true else false then
          then
        until
      ;] over file-input-lock with-lock
    ;

    \ Do file KEY?
    : do-file-key? ( file-input -- key? )
      [: { file-input }
        file-input file-input-offset @ file-input file-input-fill-size @ < if
          true
        else
          file-input file-input-file { file' }
          file' file-size@ file' tell-file >
        then
      ;] over file-input-lock with-lock
    ;

    \ Do file ACCEPT-RAW
    : do-file-accept-raw ( addr bytes delimiter file-input -- bytes' )
      [: { addr bytes delimiter file-input -- bytes' }
        file-input file-input-fill-size @ file-input file-input-offset @ = if
          0 file-input file-input-offset !
          file-input file-input-buffer console-buffer-size
          file-input file-input-file read-file
          file-input file-input-fill-size !
        then
        file-input file-input-offset @ { offset }
        file-input file-input-fill-size @ offset - bytes min to bytes
        file-input file-input-buffer offset + { buf }
        delimiter if
          bytes 0 ?do
            buf i + c@ delimiter execute if i 1+ to bytes leave then
          loop
        then
        buf addr bytes move
        bytes file-input file-input-offset +!
        bytes
      ;] over file-input-lock with-lock
    ;
      
    \ Initialize file input
    : init-file-input { file file-input -- }
      file-input file-input-lock init-lock
      file-input file-input-file file clone-file
      0 file-input file-input-offset !
      0 file-input file-input-fill-size !
      file-input dup file-key ['] do-file-key bind
      file-input dup file-key? ['] do-file-key? bind
      file-input dup file-accept-raw ['] do-file-accept-raw bind
    ;
    
  end-module

  \ Set the current input to a file within an xt
  : with-file-input ( file xt -- )
    file-input-size [: { file-input }
      swap file-input init-file-input
      file-input [:
        dup file-key
        swap dup file-key?
        swap file-accept-raw
        3 roll console::with-input-and-accept-raw
      ;] try
      file-input file-input-file close-file
      file-input file-input-file destroy
      ?raise
    ;] with-aligned-allot
  ;
  
  \ Set the current output to a file within an xt
  : with-file-output ( file xt -- )
    file-output-size [: { file-output }
      swap file-output init-file-output
      file-output [:
        dup file-emit
        swap ['] true
        swap dup file-flush-console
        swap file-type
        4 roll console::with-output-and-type
      ;] try
      file-output file-flush-console execute
      file-output file-output-file close-file
      file-output file-output-file destroy
      ?raise
    ;] with-aligned-allot
  ;

  \ Set the current error output to a file within an xt
  : with-file-error-output ( file xt -- )
    file-output-size [: { file-output }
      swap file-output init-file-output
      file-output [:
        dup file-emit
        swap ['] true
        swap dup file-flush-console
        swap file-type
        4 roll console::with-error-output-and-type
      ;] try
      file-output file-flush-console execute
      file-output file-output-file close-file
      file-output file-output-file destroy
      ?raise
    ;] with-aligned-allot
  ;
  
end-module

: init ( -- ) init fat32::fat32-internal::init-fat32 ;

reboot

