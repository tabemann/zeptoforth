variable img-size
s" test.img" slurp-file img-size ! img !
bpb-root root-cluster !
' impl-file-name@ is file-name@
' impl-lookup-entry is lookup-entry
' impl-remove-lfn is remove-lfn
create ent 40 allot
create name-buf 800 allot
: t ( ... xt -- ... ) catch ?dup if ."   EXC: " dup 0< if . else execute then then ;
: (mk) ( addr u -- )
  2dup bpb-root 0 impl-entry-exists? triggers x-entry-already-exists
  2dup validate-new-name
  0 0 0 bpb-root 0 create-entry 2drop ;
: mk ( addr u -- ) cr ." mk " 2dup type ['] (mk) t ;
: (name-in) ( bytes addr u -- )
  bpb-root 0 lookup-entry 2dup ent -rot 0 entry@ bpb-root global-index
  >r name-buf swap ent r> bpb-root 0 entry-name@ ." [" type ." ] " ;
: name-in ( bytes addr u -- ) cr ." read " ['] (name-in) t ;
: emoji-name ( n -- addr u ) \ n copies of U+1F600
  dup 0 ?do $F0 pad i 4 * + c! $9F pad i 4 * + 1+ c! $98 pad i 4 * + 2 + c! $80 pad i 4 * + 3 + c! loop
  pad swap 4 * ;
s" emoji 😀 name.txt" mk
s" abcdefghijkl😀 pair across entries.txt" mk
s" EMOJI 😀 NAME.TXT" bpb-root 0 impl-entry-exists? cr ." case-insensitive lookup: " .
s" emoji 😁 name.txt" bpb-root 0 impl-entry-exists? ." different emoji: " .
800 s" emoji 😀 name.txt" name-in
800 s" ABCDEFGHIJKL😀 pair across entries.txt" name-in
17 s" emoji 😀 name.txt" name-in
127 emoji-name 2dup mk
bpb-root 0 impl-entry-exists? cr ." 254 units present: " .
cr ." 256 units: "
128 emoji-name ' validate-name t
create bad 4 allot $ED bad c! $A0 bad 1+ c! $80 bad 2 + c! char x bad 3 + c!
cr ." UTF-8 encoded surrogate: " bad 4 ' validate-name t
create root-dir 0 , bpb-root ,
: (stored) ( addr u -- ) name-buf 800 ent root-dir read-named-entry ." [" type ." ] " ;
: stored ( addr u -- ) cr ." stored name of " 2dup type ."  is " ['] (stored) t ;
s" EMOJI 😀 NAME.TXT" stored
s" FILE NUMBER 30.DAT" stored
s" FILEN~31.DAT" stored
s" LOWER.TXT" stored
s" not present" stored
img @ img-size @ s" test.img" w/o create-file throw dup >r write-file throw r> close-file throw
cr bye
