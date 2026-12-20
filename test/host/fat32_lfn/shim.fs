\ gforth stand-ins for the zeptoforth words the FAT32 name code depends on
: u/ ( u1 u2 -- q ) 0 swap um/mod nip ;
: umod ( u1 u2 -- r ) 0 swap um/mod drop ;
: not invert ;
: h@ ( a -- h ) dup c@ swap 1+ c@ 8 lshift or ;
: h! ( h a -- ) 2dup c! swap 8 rshift swap 1+ c! ;
: l@ ( a -- u ) dup h@ swap 2 + h@ 16 lshift or ;
: l! ( u a -- ) 2dup h! swap 16 rshift swap 2 + h! ;
: unaligned-h@ h@ ;
: 3dup 2 pick 2 pick 2 pick ;
: ?raise throw ;
: try catch ;
: (averts) ( f xt -- ) swap 0= if throw else drop then ;
: averts ' postpone literal postpone (averts) ; immediate
: (triggers) ( f xt -- ) swap if throw else drop then ;
: triggers ' postpone literal postpone (triggers) ; immediate
: x-file-name-format ." unsupported filename" ;
: x-forbidden-dir ." forbidden directory name" ;
: x-entry-not-found ." directory entry not found" ;
: x-entry-already-exists ." directory entry already exists" ;
: x-open ." open" ;
: equal-strings? ( a1 u1 a2 u2 -- f ) compare 0= ;
: up ( c -- c' ) dup [char] a >= over [char] z <= and if 32 - then ;
: equal-case-strings? { a1 u1 a2 u2 -- f }
  u1 u2 <> if false exit then
  u1 0 ?do a1 i + c@ up a2 i + c@ up <> if false unloop exit then loop true ;
: with-allot ( bytes xt -- ) swap allocate throw dup >r swap execute r> free throw ;
: with-aligned-allot with-allot ;
: with-object with-allot ;
32 constant entry-size
512 constant sector-size

variable img
: sector ( n -- addr ) 512 * img @ + ;
: bpb-spc img @ 13 + c@ ;
: bpb-rsvd img @ 14 + h@ ;
: bpb-nfats img @ 16 + c@ ;
: bpb-fatsz img @ 36 + l@ ;
: bpb-root img @ 44 + l@ ;
: data-start bpb-rsvd bpb-nfats bpb-fatsz * + ;
: cluster>addr ( cluster -- addr ) 2 - bpb-spc * data-start + sector ;
: fat-addr ( cluster fat -- addr ) bpb-fatsz * bpb-rsvd + sector swap 4 * + ;
: fat@ ( cluster fat fs -- link ) drop fat-addr l@ ;
: dir-cluster-entry-count@ ( fs -- n ) drop bpb-spc 16 * ;
: find-entry { index cluster fs -- index cluster }
  begin index fs dir-cluster-entry-count@ >= while
    index fs dir-cluster-entry-count@ - to index
    cluster 0 fs fat@ $0FFFFFFF and dup 2 >= over $0FFFFFEF <= and if
      to cluster
    else
      drop -1 -1 exit
    then
  repeat
  index cluster ;
: entry-addr ( index cluster fs -- addr )
  find-entry over -1 = abort" out of range entry" cluster>addr swap 32 * + ;
: entry@ ( entry index cluster fs -- ) entry-addr swap 32 move ;
: entry! ( entry index cluster fs -- ) entry-addr 32 move ;
variable clusters-allocated
: allocate-link-cluster ( cluster fs -- cluster' )
  drop 3 begin dup 0 fat-addr l@ 0<> while 1+ repeat
  $0FFFFFF8 over 0 fat-addr l! $0FFFFFF8 over 1 fat-addr l!
  tuck swap 2dup 0 fat-addr l! 1 fat-addr l!
  1 clusters-allocated +! ;
: init-dir-cluster ( cluster fs -- ) drop cluster>addr bpb-spc 512 * erase ;
: with-fat32-lock ( xt fs -- ) drop execute ;
: delete-entry ( index cluster fs -- ) entry-addr $E5 swap c! ;
: file-open-count 2drop 0 ;
: dir-open-count 2drop 0 ;

40 constant <fat32-entry>
: short-file-name ;
: short-file-ext 8 + ;
: file-attributes 11 + ;
: nt-vfat-case 12 + ;
: create-time-fine 13 + ;
: access-date 18 + ;
: entry-file-size 28 + ;
: buffer>entry ( addr entry -- ) 32 move ;
: entry>buffer ( addr entry -- ) swap 32 move ;
: first-cluster! ( cluster entry -- ) 2dup 26 + h! swap 16 rshift swap 20 + h! ;
: first-cluster@ ( entry -- cluster ) dup 26 + h@ swap 20 + h@ 16 lshift or ;
: init-blank-entry ( entry -- ) dup 32 erase dup 11 bl fill $E5 swap c! ;
: init-end-entry ( entry -- ) 32 erase ;
: entry-end? c@ 0= ;
: entry-deleted? c@ $E5 = ;
: entry-file? 11 + c@ $58 and 0= ;
: entry-dir? 11 + c@ $10 and 0<> ;
: entry-lfn? 11 + c@ $0F = ;
: entry-lfn-end? c@ dup $E5 = if drop false else $40 and 0<> then ;
8 constant date-time-size
: date-time@ drop ;
46 9 lshift 12 5 lshift or 18 or constant test-date
: create-date-time! ( date-time entry -- ) nip test-date swap 16 + h! ;
: modify-date-time! ( date-time entry -- ) nip test-date swap 24 + h! ;
: dir-fs ;
: dir-start-cluster cell+ ;
defer file-name@
defer lookup-entry
defer remove-lfn
: x-different-fs ." directories are in different filesystems" ;
: x-move-into-self ." directory cannot be moved into itself" ;
variable root-cluster
: root-dir-cluster ( fs -- addr ) drop root-cluster ;
defer entry-exists?

\ Convert a directory entry location to an index from the start of a directory
: global-index { index cluster start -- index' }
  begin start cluster <> while
    index 0 dir-cluster-entry-count@ + to index
    start 0 0 fat@ $0FFFFFFF and to start
  repeat
  index ;
