; features/datalog_serial.asm: the serial interrupt routines, 0x01FD to 0x02DC (224 bytes).
; DATALOG_PROTOCOL 0 keeps the factory tester routine. 1 puts the HRE stream routines in its place:
; the receive interrupt takes the one-byte requests, the transmit interrupt sends a frame out of
; its buffer, and features/datalog_service.asm builds the frames from the main loop.
                ASSERT  $ == 001FDh, "int_serial_rx moved"
                IF HRE_STREAM
; ---- HRE stream v1 ----
; RAM. The factory routine's own bytes (378h to 37Eh) are free once it is gone; 3D8h to 3F5h are
; named by no instruction of the factory program and stayed zero on the emulator (README.md).
HRE_LEFT        EQU     00378h                 ; r0: bytes still to hand to the port, plus one; zero when nothing is going out
HRE_ASKED       EQU     00379h                 ; r1: bit 0 one frame, bit 1 the ID frame, bit 2 streaming
HRE_PERIOD      EQU     0037Ah                 ; r2: the least time from frame to frame, in 256 ticks
HRE_START       EQU     0037Bh                 ; r3: the high byte of the tick the last frame started at
                                               ; er2 (37Ch): the next byte to send; the list and the sums while a frame is built
                                               ; r6 (37Eh): scratch of the main loop's part
HRE_BUF         EQU     003D8h                 ; the frame: A5 5A, type, length, sequence, tick (2), payload, check (2)
HRE_X1          EQU     003F2h                 ; the main loop's X1 while a frame is built
HRE_NOW         EQU     003F4h                 ; the tick as the main loop's part read it
HRE_VERSION     EQU     1
HRE_WORDS       EQU     (hre_bytes - hre_words) / 2
HRE_BYTES       EQU     (hre_list_end - hre_bytes) / 2
HRE_LEN         EQU     HRE_WORDS * 2 + HRE_BYTES
                ASSERT  HRE_BUF + 9 + HRE_LEN <= HRE_X1, "the frame does not fit its buffer"

; Receive: one byte is one request, so nothing is ever left waiting for more.
;   C0..CF  stream, a frame every n * 6.55 ms at the least (n = 0: back to back)
;   D0      one frame        E0  the ID frame        F0  stop
; Every other byte is ignored. Entry and exit are the factory routine's: the injector and
; ignition timers stay enabled while this runs.
int_serial_rx:  L       A, 0f4h
                ST      A, IE
                MOV     PSW, #00102h
                MOV     LRB, #0006fh
                LB      A, SRBUF
                CMPB    A, #0c0h
                JLT     hre_int_end
                CMPB    A, #0d0h
                JGE     hre_rx_one
                ANDB    A, #00fh
                SLLB    A
                SLLB    A
                SLLB    A
                STB     A, r2
                MOVB    r1, #004h
                SJ      hre_int_end
hre_rx_one:     JNE     hre_rx_id
                MOVB    r1, #001h
                SJ      hre_int_end
hre_rx_id:      CMPB    A, #0e0h
                JNE     hre_rx_stop
                MOVB    r1, #002h
                SJ      hre_int_end
hre_rx_stop:    CMPB    A, #0f0h
                JNE     hre_int_end
                CLRB    r1
                SJ      hre_int_end

; Transmit: the port has taken a byte out of its buffer register and wants the next. It is asked
; once more after the last byte, and that is when the frame is done.
hre_serial_tx:  L       A, 0f4h
                ST      A, IE
                MOV     PSW, #00102h
                MOV     LRB, #0006fh
                LB      A, r0
                JEQ     hre_int_end
                DECB    r0
                CMPB    A, #001h
                JEQ     hre_int_end
                MOV     DP, er2
                LB      A, [DP]
                STB     A, STBUF
                ADD     er2, #00001h
hre_int_end:    L       A, 0f2h
                ANDB    PSWH, #0feh
                ST      A, IE
                RTI

; Adds the byte in A to the two sums in r4 and r5, modulo 255: a carry out is added back in.
hre_add:        ADDB    A, r4
                JGE     hre_add_1
                ADDB    A, #001h
hre_add_1:      STB     A, r4
                ADDB    A, r5
                JGE     hre_add_2
                ADDB    A, #001h
hre_add_2:      STB     A, r5
                RT

; Stores the two sums at DP, each brought into 0..254.
hre_put:        LB      A, r4
                CMPB    A, #0ffh
                JNE     hre_put_1
                CLRB    A
hre_put_1:      STB     A, [DP]
                INC     DP
                LB      A, r5
                CMPB    A, #0ffh
                JNE     hre_put_2
                CLRB    A
hre_put_2:      STB     A, [DP]
                RT

; What a frame holds, for the program on the PC: it finds "HRES" in the image and reads the list.
; The two-byte values come first. Each entry is the RAM address the value is copied from.
hre_about:      DB      048h, 052h, 045h, 053h ; "HRES"
                DB      HRE_VERSION, HRE_WORDS, HRE_BYTES
hre_words:      DW      000ACh                 ; time between ignition pulses: 1875000 / value is rpm
                DW      001C6h                 ; injector time
hre_bytes:      DW      000A3h                 ; manifold pressure
                DW      000B9h                 ; throttle
                DW      003C8h                 ; coolant temperature
                DW      003C0h                 ; intake air temperature
                DW      000C2h                 ; oxygen sensor
                DW      000C3h                 ; battery
                DW      000B4h                 ; road speed
                DW      0035Ch                 ; ignition advance, with its corrections
                DW      00244h                 ; ignition advance from the map
                DW      001D8h                 ; row of the low-cam maps
                DW      001D9h                 ; row of the high-cam maps
                DW      001D2h                 ; column of the maps
hre_list_end:
                DS      002DDh - $
                ELSE
; ---- factory body (verbatim from src/01fd_int_serial_rx.asm as the splitter wrote it) ----
                                               ; 01FD from 000A (DD0,???,???)
int_serial_rx:  L       A, 0f4h                ; 01FD 1 ??? ??? E5F4
                ST      A, IE                  ; 01FF 1 ??? ??? D51A
                MOV     PSW, #00102h           ; 0201 1 ??? ??? B504980201
                MOV     LRB, #0006fh           ; 0206 1 378 ??? 576F00
                JBR     off(00354h).1, label_0287 ; 0209 1 378 ??? D9547B
                RB      off(00354h).6          ; 020C 1 378 ??? C4540E
                JEQ     label_023f             ; 020F 1 378 ??? C92E
                CLR     A                      ; 0211 1 378 ??? F9
                LB      A, r5                  ; 0212 0 378 ??? 7D
                CMPB    A, #002h               ; 0213 0 378 ??? C602
                JEQ     label_0236             ; 0215 0 378 ??? C91F
                CMPB    A, r2                  ; 0217 0 378 ??? 4A
                JGE     label_0239             ; 0218 0 378 ??? CD1F
                ADDB    A, r3                  ; 021A 0 378 ??? 0B
                L       A, ACC                 ; 021B 1 378 ??? E506
                SLL     A                      ; 021D 1 378 ??? 53
                ADD     A, #tbl_6b56           ; 021E 1 378 ??? 86566B
                MOV     DP, A                  ; 0221 1 378 ??? 52
                LC      A, [DP]                ; 0222 1 378 ??? 92A8
                MOV     DP, A                  ; 0224 1 378 ??? 52
                LB      A, [DP]                ; 0225 0 378 ??? F2
                                               ; 0226 from 0237 (DD0,378,???)
label_0226:     ADDB    r6, A                  ; 0226 0 378 ??? 2681
                                               ; 0228 from 023D (DD0,378,???)
label_0228:     STB     A, STBUF               ; 0228 0 378 ??? D551
                INCB    r5                     ; 022A 0 378 ??? AD
                SB      off(00354h).6          ; 022B 0 378 ??? C4541E
                                               ; 022E from 02AA (DD0,378,???)
                                               ; 022E from 0239 (DD0,378,???)
label_022e:     L       A, 0f2h                ; 022E 1 378 ??? E5F2
                ANDB    PSWH, #0feh            ; 0230 1 378 ??? A2D0FE
                ST      A, IE                  ; 0233 1 378 ??? D51A
                RTI                            ; 0235 1 378 ??? 02
                                               ; 0236 from 0215 (DD0,378,???)
label_0236:     LB      A, r2                  ; 0236 0 378 ??? 7A
                SJ      label_0226             ; 0237 0 378 ??? CBED
                                               ; 0239 from 0218 (DD0,378,???)
label_0239:     JNE     label_022e             ; 0239 0 378 ??? CEF3
                CLRB    A                      ; 023B 0 378 ??? FA
                SUBB    A, r6                  ; 023C 0 378 ??? 2E
                SJ      label_0228             ; 023D 0 378 ??? CBE9
                                               ; 023F from 020F (DD1,378,???)
label_023f:     LB      A, r7                  ; 023F 0 378 ??? 7F
                JEQ     label_025f             ; 0240 0 378 ??? C91D
                LB      A, r5                  ; 0242 0 378 ??? 7D
                CMPB    A, #001h               ; 0243 0 378 ??? C601
                JEQ     label_0269             ; 0245 0 378 ??? C922
                ADDB    A, #001h               ; 0247 0 378 ??? 8601
                CMPB    A, r2                  ; 0249 0 378 ??? 4A
                JEQ     label_026e             ; 024A 0 378 ??? C922
                LB      A, SRBUF               ; 024C 0 378 ??? F555
                CMPB    r5, #002h              ; 024E 0 378 ??? 25C002
                JNE     label_0256             ; 0251 0 378 ??? CE03
                STB     A, r3                  ; 0253 0 378 ??? 8B
                SJ      label_0257             ; 0254 0 378 ??? CB01
                                               ; 0256 from 0251 (DD0,378,???)
label_0256:     STB     A, r4                  ; 0256 0 378 ??? 8C
                                               ; 0257 from 0254 (DD0,378,???)
                                               ; 0257 from 026C (DD0,378,???)
label_0257:     ADDB    r6, A                  ; 0257 0 378 ??? 2681
                INCB    r5                     ; 0259 0 378 ??? AD
                                               ; 025A from 0267 (DD0,378,???)
label_025a:     MOVB    r7, #002h              ; 025A 0 378 ??? 9F02
                J       label_027f             ; 025C 0 378 ??? 037F02
                                               ; 025F from 0240 (DD0,378,???)
label_025f:     MOVB    r0, r1                 ; 025F 0 378 ??? 2148
                LB      A, SRBUF               ; 0261 0 378 ??? F555
                STB     A, r1                  ; 0263 0 378 ??? 89
                STB     A, r6                  ; 0264 0 378 ??? 8E
                MOVB    r5, #001h              ; 0265 0 378 ??? 9D01
                SJ      label_025a             ; 0267 0 378 ??? CBF1
                                               ; 0269 from 0245 (DD0,378,???)
label_0269:     LB      A, SRBUF               ; 0269 0 378 ??? F555
                STB     A, r2                  ; 026B 0 378 ??? 8A
                SJ      label_0257             ; 026C 0 378 ??? CBE9
                                               ; 026E from 024A (DD0,378,???)
label_026e:     LB      A, SRBUF               ; 026E 0 378 ??? F555
                ADDB    A, r6                  ; 0270 0 378 ??? 0E
                JNE     label_027d             ; 0271 0 378 ??? CE0A
                LB      A, r1                  ; 0273 0 378 ??? 79
                ANDB    A, #0e0h               ; 0274 0 378 ??? D6E0
                CMPB    A, #020h               ; 0276 0 378 ??? C620
                JNE     label_027d             ; 0278 0 378 ??? CE03
                SB      off(00354h).7          ; 027A 0 378 ??? C4541F
                                               ; 027D from 0271 (DD0,378,???)
                                               ; 027D from 0278 (DD0,378,???)
label_027d:     CLRB    r7                     ; 027D 0 378 ??? 2715
                                               ; 027F from 025C (DD0,378,???)
label_027f:     L       A, 0f2h                ; 027F 1 378 ??? E5F2
                ANDB    PSWH, #0feh            ; 0281 1 378 ??? A2D0FE
                ST      A, IE                  ; 0284 1 378 ??? D51A
                RTI                            ; 0286 1 378 ??? 02
                                               ; 0287 from 0209 (DD1,378,???)
label_0287:     CLRB    A                      ; 0287 0 378 ??? FA
                RB      SRSTAT.3               ; 0288 0 378 ??? C5560B
                JEQ     label_028f             ; 028B 0 378 ??? C902
                ADDB    A, #001h               ; 028D 0 378 ??? 8601
                                               ; 028F from 028B (DD0,378,???)
label_028f:     RB      SRSTAT.2               ; 028F 0 378 ??? C5560A
                JEQ     label_0296             ; 0292 0 378 ??? C902
                ADDB    A, #002h               ; 0294 0 378 ??? 8602
                                               ; 0296 from 0292 (DD0,378,???)
label_0296:     STB     A, ACCH                ; 0296 0 378 ??? D507
                LB      A, SRBUF               ; 0298 0 378 ??? F555
                MOV     DP, A                  ; 029A 0 378 ??? 52
                L       A, DP                  ; 029B 1 378 ??? 42
                JEQ     label_02ac             ; 029C 1 378 ??? C90E
                SRL     A                      ; 029E 1 378 ??? 63
                JLT     label_02af             ; 029F 1 378 ??? CA0E
                L       A, [DP]                ; 02A1 1 378 ??? E2
                LB      A, ACC                 ; 02A2 0 378 ??? F506
                MOVB    off(00358h), ACCH      ; 02A4 0 378 ??? C5077C58
                                               ; 02A8 from 02B0 (DD0,378,???)
label_02a8:     STB     A, STBUF               ; 02A8 0 378 ??? D551
                SJ      label_022e             ; 02AA 0 378 ??? CB82
                                               ; 02AC from 029C (DD1,378,???)
label_02ac:     MOV     DP, #00358h            ; 02AC 1 378 ??? 625803
                                               ; 02AF from 029F (DD1,378,???)
label_02af:     LB      A, [DP]                ; 02AF 0 378 ??? F2
                SJ      label_02a8             ; 02B0 0 378 ??? CBF6
                DB  0E5h,0F4h,0D5h,01Ah,0B5h,004h,098h,002h ; 02B2
                DB  001h,067h,000h,001h,0F5h,055h,0C5h,056h ; 02BA
                DB  00Bh,0CEh,00Ch,0C5h,006h,02Fh,0C5h,007h ; 02C2
                DB  015h,0CAh,004h,0C5h,007h,098h,002h,052h ; 02CA
                DB  0F2h,0D5h,051h,0E5h,0F2h,0A2h,008h,0B5h ; 02D2
                DB  01Ah,08Ah,002h ; 02DA
; ---- end factory body ----
                ENDIF
                ASSERT  $ == 002DDh, "int_serial_rx length changed"
