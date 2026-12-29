s/X-Dokoon-Client/X-Loghmechi-Client/g
s/__Host-dokoon_/__Host-loghmechi_/g
s/dk_csrf/lc_csrf/g
s/NOT_DOKOON_ORDER/NOT_LOGHMECHI_ORDER/g
s/request_dokoon_courier/request_loghmechi_courier/g
s#/dokoon-courier#/loghmechi-courier#g
s/\bDOKOON\b/LOGHMECHI/g
s/\bdokoon(Fee|CourierFees|CourierFee|Discount|Cost|Owes)\b/loghmechi\1/g
s/\bfallbackToDokoon\b/fallbackToLoghmechi/g
s/\bDokoonCourierQuote\b/LoghmechiCourierQuote/g
s/(enum: \[[^]]*)\bdokoon\b/\1loghmechi/g
