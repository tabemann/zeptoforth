create now 16 allot create dt 16 allot create scratch 16 allot
: set ( min hour day month year addr -- ) >r r@ ! r@ 8 + c! r@ 9 + c! r@ 10 + c! r> 11 + c! ;
0 12 20 12 2026 now set
: row ( addr u attr size -- ) ent 28 + ! ent 11 + c! ent scratch now list-entry ;
: ruler cr 8 0 do ." 1234567890" loop ;
: modified ( min hour day month year -- ) dt set dt ent-dt ! ;
$10 constant dir
\ The current date/time is taken as 20 December 2026 12:00
ruler list-header.
5 9 20 12 2026 modified
s" README.TXT" 0 1234 row
s" lower.txt" 0 0 row
s" no extension" 0 512 row
s" SUBDIR" dir 0 row
s" Directory with a long name.d" dir 0 row
47 18 3 11 2026 modified
s" Long file name with spaces.text" 0 98765 row
s" archive.tar.gz" 0 4294967295 row
30 23 1 7 2026 modified
s" under six months old shows the time of day.txt" 0 100 row
59 8 30 6 2026 modified
s" six months old or more shows the year.txt" 0 100 row
0 0 1 1 1980 modified
s" earliest FAT date.txt" 0 100 row
0 0 3 1 2027 modified
s" dated in the future shows the year.txt" 0 100 row
15 14 12 12 2026 modified
s" a name of exactly fifty-six code points is not truncated" 0 56 row
s" a name of fifty-seven code points loses its last one, 'X'X" 0 57 row
s" a very long file name that goes on and on past the end of the name column.txt" 0 42 row
s" a directory name of exactly fifty-five code points fits" dir 0 row
s" a directory name longer than fifty-five code points is cut short" dir 0 row
s" naïve café.txt" 0 7 row
s" ünïcödé nämé thät ïs löng énoügh to nééd trüncätïon by code point.txt" 0 7 row
s" emoji 😀 outside the BMP.txt" 0 7 row
cr bye
