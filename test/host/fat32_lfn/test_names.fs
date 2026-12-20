variable img-size
s" test.img" slurp-file img-size ! img !
create test-dir 0 , 0 ,
bpb-root test-dir dir-start-cluster !
' impl-file-name@ is file-name@
' impl-lookup-entry is lookup-entry
' impl-remove-lfn is remove-lfn
: here-cluster test-dir dir-start-cluster @ ;
: t ( ... xt -- ... ) catch ?dup if ."   EXC: " dup 0< if . else execute then cr then ;
: (mk) ( addr u -- )
  2dup here-cluster 0 impl-entry-exists? triggers x-entry-already-exists
  2dup validate-new-name
  0 0 0 here-cluster 0 create-entry 2drop ;
: mk ( addr u -- ) cr ." mk " 2dup type ['] (mk) t ;
: (ex) ( addr u -- ) here-cluster 0 impl-entry-exists? if ."  yes" else ."  no" then ;
: ex ( addr u -- ) cr ." exists? " 2dup type ['] (ex) t ;
: (rn) ( new-addr new-u addr u -- ) test-dir <fat32-entry> ['] rename-entry with-object ;
: rn cr ." rename " 2dup type ."  -> " 2over type ['] (rn) t ;
: (rm) ( addr u -- )
  here-cluster 0 lookup-entry 2dup test-dir remove-lfn 0 delete-entry ;
: rm cr ." rm " 2dup type ['] (rm) t ;
create name-buf 800 allot
create ent 40 allot
: ls ( -- )
  cr ." --- listing"
  0 begin
    dup here-cluster 0 find-entry over -1 = if 2drop drop exit then
    ent -rot 0 entry@
    ent entry-end? if drop exit then
    ent entry-deleted? ent entry-lfn? or ent file-attributes c@ 8 and 0<> or 0= if
      cr ."   [" name-buf 800 ent 3 pick here-cluster 0 entry-name@ type ." ]  short ["
      ent 11 type ." ] case " ent nt-vfat-case c@ .
    then
    1+
  again ;
: long-name ( n -- addr u ) pad swap 2dup [char] x fill ;
: numbered ( n -- addr u ) s" file number " pad swap move 0 <# # # #> pad 12 + swap move s" .dat" pad 14 + swap move pad 18 ;

ls
s" README.TXT" mk
s" readme2.txt" mk
s" Mixed.Txt" mk
s" notes" mk
s" a long file name.text" mk
s" a long file name 2.text" mk
s" abcdefghi.txt" mk
s" abcdefghijklmnopqrstuv.wxyz" mk
s" über straße ☃.txt" mk
s" .gitignore" mk
s" name.with.dots.tar.gz" mk
s" +plus,semi;.c" mk
s" README.TXT" mk
s" readme.txt" mk
s" bad*name" mk
s" trail." mk
s" trail " mk
s" ." mk
255 long-name mk
256 long-name mk
ls
s" readme.txt" ex
s" MIXED.TXT" ex
s" mixed.txt" ex
s" A LONG FILE NAME.TEXT" ex
s" ALONGF~1.TEX" ex
s" ALONGF~2.TEX" ex
s" ALONGF~3.TEX" ex
s" a long file name" ex
s" a long file name.textx" ex
s" ÜBER straße ☃.TXT" ex
s" über straße ☃.txt" ex
s" Host Long Name.txt" ex
s" hostlo~1.txt" ex
s" SubDir" ex
s" nonexistent" ex
s" abcdefghi.tx" ex
s" abcdefghi.txt" ex
s" short.txt" s" a long file name.text" rn
s" Read Me Please.markdown" s" README.TXT" rn
s" NOTES" s" notes" rn
s" readme2.txt" s" NOTES" rn
s" a long file name 2.TEXT" s" a long file name 2.text" rn
s" x" s" nonexistent" rn
s" abcdefghi.txt" rm
s" .gitignore" rm
s" nonexistent" rm
ls
: many 40 0 do i numbered mk loop ;
many
s" file number 05.dat" rm
s" file number 06.dat" rm
s" x.y" mk
s" reuses a freed run of entries.txt" mk
s" file number 39.dat" ex
s" FILE NUMBER 00.DAT" ex
s" FILENU~9.DAT" ex
ls
cr ." clusters allocated: " clusters-allocated @ .
img @ img-size @ s" test.img" w/o create-file throw dup >r write-file throw r> close-file throw
cr bye
