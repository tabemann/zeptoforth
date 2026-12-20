: compat::u.r ( u width -- ) u.r ;
: date-time-year ; : date-time-month 8 + ; : date-time-day 9 + ; : date-time-hour 10 + ; : date-time-minute 11 + ;
create ent 40 allot  variable ent-dt
: entry-dir? 11 + c@ $10 and 0<> ; : entry-file? 11 + c@ $58 and 0= ; : entry-file-size 28 + ;
: modify-date-time@ ( date-time entry -- ) drop ent-dt @ swap 16 move ;
