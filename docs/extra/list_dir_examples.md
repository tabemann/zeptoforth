# `list-dir` Output Examples

Output of `fat32-tools::list-dir` for a range of entries. It is produced by the listing words of `src/common/forth/fat32_tools.fs` run under gforth by `test/host/fat32_lfn/run.sh`, with the current date/time taken as 20 December 2026 12:00. The first line is a column ruler and is not part of the output.

```
12345678901234567890123456789012345678901234567890123456789012345678901234567890
filename                                                  file size modified
-------------------------------------------------------- ---------- ------------
README.TXT                                                     1234 Dec 20 09:05
lower.txt                                                         0 Dec 20 09:05
no extension                                                    512 Dec 20 09:05
SUBDIR/                                                             Dec 20 09:05
Directory with a long name.d/                                       Dec 20 09:05
Long file name with spaces.text                               98765 Nov  3 18:47
archive.tar.gz                                           4294967295 Nov  3 18:47
under six months old shows the time of day.txt                  100 Jul  1 23:30
six months old or more shows the year.txt                       100 Jun 30  2026
earliest FAT date.txt                                           100 Jan  1  1980
dated in the future shows the year.txt                          100 Jan  3  2027
a name of exactly fifty-six code points is not truncated         56 Dec 12 14:15
a name of fifty-seven code points loses its last one, 'X         57 Dec 12 14:15
a very long file name that goes on and on past the end o         42 Dec 12 14:15
a directory name of exactly fifty-five code points fits/            Dec 12 14:15
a directory name longer than fifty-five code points is /            Dec 12 14:15
naïve café.txt                                                    7 Dec 12 14:15
ünïcödé nämé thät ïs löng énoügh to nééd trüncätïon by c          7 Dec 12 14:15
emoji 😀 outside the BMP.txt                                       7 Dec 12 14:15
```

Each line is 80 code points wide: a name column of 56, the file size in 10, and the modification time in 12, separated by single spaces.

| Entries | Shows |
| --- | --- |
| `README.TXT`, `lower.txt`, `no extension` | Short names, with case as stored; a file of zero length; a name without an extension |
| `SUBDIR/`, `Directory with a long name.d/` | Directories end in `/` and have no size |
| `archive.tar.gz` | The largest file size, 4294967295 bytes, fills the size column |
| `under six months old ...`, `six months old or more ...` | The time of day is shown for a modification time less than six months before the current date, and the year otherwise |
| `earliest FAT date.txt`, `dated in the future ...` | The year is shown for old and for future modification times |
| `a name of exactly fifty-six ...`, `a name of fifty-seven ...`, `a very long file name ...` | A name of 56 code points fits; longer names are truncated to 56 |
| `a directory name of exactly fifty-five ...`, `a directory name longer ...` | A directory name is truncated to 55 code points so that its `/` is kept |
| `naïve café.txt`, `ünïcödé nämé ...` | Padding and truncation count code points, not bytes |
| `emoji 😀 outside the BMP.txt` | A character outside the Basic Multilingual Plane counts as one code point; it is two cells wide on most terminals, so the following columns shift by one |

`fat32-tools::list-file-info` lists the full name and both date/times of a single entry.
