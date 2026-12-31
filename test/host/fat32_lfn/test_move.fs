variable img-size
s" test.img" slurp-file img-size ! img !
bpb-root root-cluster !
' impl-file-name@ is file-name@
' impl-lookup-entry is lookup-entry
' impl-remove-lfn is remove-lfn
create ent 40 allot
create root-dir 0 , bpb-root ,
create sub-dir 0 , 0 ,
create other-dir 0 , 0 ,
create inner-dir 0 , 0 ,
: dir-cluster ( addr u dir -- cluster )
  dir-start-cluster @ 0 lookup-entry ent -rot 0 entry@ ent first-cluster@ ;
: t ( ... xt -- ... ) catch ?dup if ."   EXC: " dup 0< if . else execute then then ;
: (mv) ( new-addr new-u new-dir addr u dir -- )
  <fat32-entry> ['] move-dir-entry with-object ;
: mv ( new-addr new-u new-dir addr u dir -- ) cr ." move " 2 pick 2 pick type ['] (mv) t ;
: ex ( addr u dir -- ) cr ." exists? " 2 pick 2 pick type
  dir-start-cluster @ 0 impl-entry-exists? if ."  yes" else ."  no" then ;
s" SubDir" root-dir dir-cluster sub-dir dir-start-cluster !
s" Other Dir" root-dir dir-cluster other-dir dir-start-cluster !
s" Inner Dir" other-dir dir-cluster inner-dir dir-start-cluster !
s" moved from root.txt" sub-dir s" Mixed.Txt" root-dir mv
s" Mixed.Txt" root-dir ex
s" moved from root.txt" sub-dir ex
s" Back In Root.txt" root-dir s" moved from root.txt" sub-dir mv
s" Back In Root.txt" root-dir ex
s" Other Dir moved" sub-dir s" Other Dir" root-dir mv
s" Other Dir" root-dir ex
s" Other Dir moved" sub-dir ex
s" .." other-dir dir-cluster sub-dir dir-start-cluster @ = cr ." .. of moved dir is SubDir: " .
s" SubDir" inner-dir s" SubDir" root-dir mv
s" SubDir" sub-dir s" SubDir" root-dir mv
s" lower.txt" sub-dir s" Back In Root.txt" root-dir mv
s" lower.txt" sub-dir s" lower.txt" root-dir mv
s" lower.txt" sub-dir s" Back In Root.txt" root-dir mv
s" Top Level Again" root-dir s" Inner Dir" other-dir mv
s" .." inner-dir dir-cluster cr ." .. of dir moved to root is 0: " .
s" same dir rename.txt" root-dir s" Back In Root.txt" root-dir mv
s" same dir rename.txt" root-dir ex
img @ img-size @ s" test.img" w/o create-file throw dup >r write-file throw r> close-file throw
cr bye
