variable img-size
s" test.img" slurp-file img-size ! img !
create test-dir 0 , 0 ,
bpb-root test-dir dir-start-cluster !
' impl-file-name@ is file-name@
' impl-lookup-entry is lookup-entry
' impl-remove-lfn is remove-lfn
: here-cluster test-dir dir-start-cluster @ ;
create ent 40 allot
create name-buf 800 allot
: name-in ( bytes addr u -- ) \ print name of an entry read into a buffer of a given size
  here-cluster 0 lookup-entry 2dup ent -rot 0 entry@ here-cluster global-index ( bytes index )
  >r name-buf swap ent r> here-cluster 0 entry-name@ ." [" type ." ] " ;
cr 800 s" Read Me Please.markdown" name-in
cr 23 s" Read Me Please.markdown" name-in
cr 22 s" Read Me Please.markdown" name-in
cr 12 s" Read Me Please.markdown" name-in
cr 11 s" Read Me Please.markdown" name-in
cr 12 s" lower.txt" name-in
cr 12 s" SubDir" name-in
s" SubDir" here-cluster 0 lookup-entry ent -rot 0 entry@ ent first-cluster@ test-dir dir-start-cluster !
cr s" ." here-cluster 0 impl-entry-exists? .
s" .." here-cluster 0 impl-entry-exists? .
s" ..." ' validate-name catch . 2drop
s" inner long name.txt" 0 0 0 here-cluster 0 create-entry 2drop
cr 800 s" INNER LONG NAME.TXT" name-in
cr 800 s" ." name-in 800 s" .." name-in
img @ img-size @ s" test.img" w/o create-file throw dup >r write-file throw r> close-file throw
cr bye
