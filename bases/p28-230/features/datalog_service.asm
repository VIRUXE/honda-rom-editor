; features/datalog_service.asm: what the main loop does for the serial line, VCAL 4, 0x25A1 to 0x269E.
; DATALOG_PROTOCOL 0 keeps the factory part, which carries out a tester's request (0x25A1 to 0x2685).
; 1 puts the HRE stream's part in its place: when a frame has been asked for, or the stream's time
; has come, it copies the values into the buffer in one go, adds the header and the check, and
; hands the first byte to the port. features/datalog_serial.asm sends the rest.
; VCAL 4 is called from 29 places of the main loop, so a request waits a fraction of a pass.
                ASSERT  $ == 025A1h, "vcal_4 moved"
                IF HRE_STREAM
HRE_STUCK       EQU     64                     ; 52 ms: a frame that has not left by then is given up
; A and DP are free here, as in the factory part; X1 and LRB are given back.
vcal_4:         MOV     DP, #HRE_ASKED
                LB      A, [DP]
                JNE     hre_service
                J       label_2686
hre_out:        MOV     LRB, #00041h
                J       label_2686
hre_service:    MOV     LRB, #0006fh
                L       A, TM0                 ; the tick: 3.2 us a count, round in 0.21 s
                ST      A, off(HRE_NOW)
                LB      A, off(HRE_NOW + 1)
                SUBB    A, r3
                STB     A, r6                  ; time since the last frame started, in 256 ticks
                LB      A, r0
                JEQ     hre_idle
                LB      A, r6                  ; a frame is going out
                CMPB    A, #HRE_STUCK
                JLT     hre_out
                CLRB    r0
                SJ      hre_out
hre_idle:       JBS     off(HRE_ASKED).1, hre_id
                JBS     off(HRE_ASKED).0, hre_data
                LB      A, r6                  ; streaming: is it time?
                CMPB    A, r2
                JLT     hre_out
hre_data:       RB      off(HRE_ASKED).0
                MOV     off(HRE_X1), X1
                MOV     X1, #HRE_BUF + 7
                MOV     er2, #hre_words
hre_word:       MOV     DP, er2                ; a two-byte value is read in one step
                CLR     A
                LC      A, [DP]
                MOV     DP, A
                L       A, [DP]
                ST      A, 00000h[X1]
                INC     X1
                INC     X1
                ADD     er2, #00002h
                CMP     er2, #hre_bytes
                JNE     hre_word
hre_byte:       MOV     DP, er2
                CLR     A
                LC      A, [DP]
                MOV     DP, A
                LB      A, [DP]
                STB     A, 00000h[X1]
                INC     X1
                ADD     er2, #00002h
                CMP     er2, #hre_list_end
                JNE     hre_byte
                MOV     X1, off(HRE_X1)
                MOV     off(HRE_BUF + 2), #HRE_LEN * 256 + 2 ; type 2: values
                SJ      hre_close
hre_id:         RB      off(HRE_ASKED).1
                MOV     off(HRE_BUF + 2), #5 * 256 + 1 ; type 1: the ID, five bytes
                MOV     off(HRE_BUF + 7), #HRE_WORDS * 256 + HRE_VERSION
                MOVB    off(HRE_BUF + 9), #HRE_BYTES
                CLR     er2                    ; the check of the list, so the PC knows it has the same one
                MOV     DP, #hre_words
                CLRB    A
hre_hash:       LCB     A, [DP]
                CAL     hre_add
                INC     DP
                CMP     DP, #hre_list_end
                JNE     hre_hash
                MOV     DP, #HRE_BUF + 10
                CAL     hre_put
hre_close:      MOV     off(HRE_BUF), #05aa5h  ; sync: A5 5A
                INCB    off(HRE_BUF + 4)       ; sequence
                L       A, off(HRE_NOW)
                ST      A, off(HRE_BUF + 5)    ; tick
                MOVB    r3, off(HRE_NOW + 1)
                CLR     er2                    ; the check: type, length, sequence, tick and payload
                LB      A, off(HRE_BUF + 3)
                ADDB    A, #005h
                STB     A, r6
                MOV     DP, #HRE_BUF + 2
hre_sum:        LB      A, [DP]
                CAL     hre_add
                INC     DP
                DECB    r6
                LB      A, r6
                JNE     hre_sum
                CAL     hre_put
                MOV     er2, #HRE_BUF + 1      ; the transmit interrupt goes on from the second byte
                LB      A, off(HRE_BUF + 3)
                ADDB    A, #009h
                STB     A, r0
                LB      A, #0a5h
                STB     A, STBUF
                J       hre_out
                DS      02686h - $
                ELSE
; ---- factory body (verbatim from src/25a1_vcal_4.asm as the splitter wrote it, 0x25A1 to 0x2685) ----
                                               ; 25A1 from 3946 (DD1,208,180)
                                               ; 25A1 from 3A46 (DD0,208,180)
                                               ; 25A1 from 3B3A (DD1,208,180)
                                               ; 25A1 from 5FB1 (DD0,208,180)
                                               ; 25A1 from 3CA8 (DD0,208,180)
                                               ; 25A1 from 3DEB (DD0,208,180)
                                               ; 25A1 from 3E14 (DD0,208,180)
                                               ; 25A1 from 3EE4 (DD0,208,180)
                                               ; 25A1 from 5FB8 (DD0,208,180)
                                               ; 25A1 from 5FBF (DD0,208,180)
                                               ; 25A1 from 3FC1 (DD0,208,180)
                                               ; 25A1 from 3FE2 (DD0,208,180)
                                               ; 25A1 from 3FFA (DD0,208,180)
                                               ; 25A1 from 4011 (DD0,208,180)
                                               ; 25A1 from 4034 (DD0,208,180)
                                               ; 25A1 from 4045 (DD0,208,180)
                                               ; 25A1 from 4063 (DD0,208,180)
                                               ; 25A1 from 4154 (DD0,208,180)
                                               ; 25A1 from 4272 (DD0,208,180)
                                               ; 25A1 from 5FC6 (DD0,208,180)
                                               ; 25A1 from 5FCA (DD0,208,180)
                                               ; 25A1 from 44F8 (DD0,208,180)
                                               ; 25A1 from 45C4 (DD1,208,180)
                                               ; 25A1 from 47EB (DD0,208,180)
                                               ; 25A1 from 498D (DD0,208,180)
                                               ; 25A1 from 49D9 (DD0,208,180)
                                               ; 25A1 from 5FD4 (DD1,208,180)
                                               ; 25A1 from 4AE2 (DD1,208,180)
                                               ; 25A1 from 37B4 (DD1,208,180)
vcal_4:         NOP                            ; 25A1 1 208 180 00
                NOP                            ; 25A2 1 208 180 00
                NOP                            ; 25A3 1 208 180 00
                MOV     DP, #00354h            ; 25A4 1 208 180 625403
                MB      C, [DP].1              ; 25A7 1 208 180 C229
                JLT     label_25ae             ; 25A9 1 208 180 CA03
                J       label_2686             ; 25AB 1 208 180 038626
                                               ; 25AE from 25A9 (DD1,208,180)
label_25ae:     MOV     DP, #00354h            ; 25AE 1 208 180 625403
                RB      [DP].7                 ; 25B1 1 208 180 C20F
                JNE     label_25b8             ; 25B3 1 208 180 CE03
                J       label_2686             ; 25B5 1 208 180 038626
                                               ; 25B8 from 25B3 (DD1,208,180)
label_25b8:     MOV     DP, #00379h            ; 25B8 1 208 180 627903
                LB      A, [DP]                ; 25BB 0 208 180 F2
                CMPB    A, #020h               ; 25BC 0 208 180 C620
                JNE     label_25d7             ; 25BE 0 208 180 CE17
                L       A, 0ach                ; 25C0 1 208 180 E5AC
                MOV     DP, #0038eh            ; 25C2 1 208 180 628E03
                ST      A, [DP]                ; 25C5 1 208 180 D2
                MOV     DP, #003d4h            ; 25C6 1 208 180 62D403
                L       A, [DP]                ; 25C9 1 208 180 E2
                MOV     DP, #00390h            ; 25CA 1 208 180 629003
                ST      A, [DP]                ; 25CD 1 208 180 D2
                MOV     DP, #0037ch            ; 25CE 1 208 180 627C03
                LB      A, [DP]                ; 25D1 0 208 180 F2
                ADDB    A, #003h               ; 25D2 0 208 180 8603
                J       label_2665             ; 25D4 0 208 180 036526
                                               ; 25D7 from 25BE (DD0,208,180)
label_25d7:     CMPB    A, #030h               ; 25D7 0 208 180 C630
                JLT     label_2604             ; 25D9 0 208 180 CA29
                CMPB    A, #036h               ; 25DB 0 208 180 C636
                JGT     label_2604             ; 25DD 0 208 180 C825
                CMPB    A, #030h               ; 25DF 0 208 180 C630
                JEQ     label_25fb             ; 25E1 0 208 180 C918
                JBR     off(00210h).7, label_25fb ; 25E3 0 208 180 DF1015
                MOV     DP, #00378h            ; 25E6 0 208 180 627803
                CMPB    A, [DP]                ; 25E9 0 208 180 C2C2
                JNE     label_25f5             ; 25EB 0 208 180 CE08
                MOV     DP, #0039bh            ; 25ED 0 208 180 629B03
                STB     A, [DP]                ; 25F0 0 208 180 D2
                                               ; 25F1 from 25F9 (DD0,208,180)
label_25f1:     LB      A, #028h               ; 25F1 0 208 180 7728
                SJ      label_2600             ; 25F3 0 208 180 CB0B
                                               ; 25F5 from 25EB (DD0,208,180)
label_25f5:     CMPB    off(002e6h), #000h     ; 25F5 0 208 180 C4E6C000
                JNE     label_25f1             ; 25F9 0 208 180 CEF6
                                               ; 25FB from 25E1 (DD0,208,180)
                                               ; 25FB from 25E3 (DD0,208,180)
label_25fb:     CLRB    A                      ; 25FB 0 208 180 FA
                MOV     DP, #0039bh            ; 25FC 0 208 180 629B03
                STB     A, [DP]                ; 25FF 0 208 180 D2
                                               ; 2600 from 25F3 (DD0,208,180)
label_2600:     STB     A, off(002e6h)         ; 2600 0 208 180 D4E6
                SJ      label_2663             ; 2602 0 208 180 CB5F
                                               ; 2604 from 25D9 (DD0,208,180)
                                               ; 2604 from 25DD (DD0,208,180)
label_2604:     CMPB    A, #021h               ; 2604 0 208 180 C621
                JNE     label_2686             ; 2606 0 208 180 CE7E
                MOV     DP, #0037bh            ; 2608 0 208 180 627B03
                LB      A, [DP]                ; 260B 0 208 180 F2
                SRLB    A                      ; 260C 0 208 180 63
                JGE     label_264c             ; 260D 0 208 180 CD3D
                CLR     A                      ; 260F 1 208 180 F9
                ST      A, (00112h-00180h)[USP] ; 2610 1 208 180 D392
                ST      A, (00114h-00180h)[USP] ; 2612 1 208 180 D394
                ST      A, off(00212h)         ; 2614 1 208 180 D412
                ST      A, off(00214h)         ; 2616 1 208 180 D414
                RB      off(0021ah).1          ; 2618 1 208 180 C41A09
                ST      A, 098h                ; 261B 1 208 180 D598
                ST      A, 09ah                ; 261D 1 208 180 D59A
                ST      A, 09ch                ; 261F 1 208 180 D59C
                CLRB    A                      ; 2621 0 208 180 FA
                STB     A, 0eah                ; 2622 0 208 180 D5EA
                STB     A, off(002a7h)         ; 2624 0 208 180 D4A7
                STB     A, off(002a8h)         ; 2626 0 208 180 D4A8
                MOV     DP, #001a9h            ; 2628 0 208 180 62A901
                                               ; 262B from 2635 (DD0,208,180)
label_262b:     LCB     A, tbl_6ab3[DP]        ; 262B 0 208 180 92ABB36A
                STB     A, [DP]                ; 262F 0 208 180 D2
                INC     DP                     ; 2630 0 208 180 72
                CMP     DP, #001b6h            ; 2631 0 208 180 92C0B601
                JNE     label_262b             ; 2635 0 208 180 CEF4
                RB      off(00218h).5          ; 2637 0 208 180 C4180D
                RB      off(00218h).6          ; 263A 0 208 180 C4180E
                SB      off(00232h).2          ; 263D 0 208 180 C4321A
                SB      off(00232h).3          ; 2640 0 208 180 C4321B
                CAL     dtc_diag_subroutine_5505 ; 2643 0 208 180 320555
                RB      off(00232h).2          ; 2646 0 208 180 C4320A
                RB      off(00232h).3          ; 2649 0 208 180 C4320B
                                               ; 264C from 260D (DD0,208,180)
label_264c:     MOV     DP, #0037bh            ; 264C 0 208 180 627B03
                LB      A, [DP]                ; 264F 0 208 180 F2
                SRLB    A                      ; 2650 0 208 180 63
                SRLB    A                      ; 2651 0 208 180 63
                JGE     label_2663             ; 2652 0 208 180 CD0F
                SB      off(00232h).0          ; 2654 0 208 180 C43218
                SB      off(00232h).1          ; 2657 0 208 180 C43219
                CAL     dtc_diag_subroutine_5513 ; 265A 0 208 180 321355
                RB      off(00232h).0          ; 265D 0 208 180 C43208
                RB      off(00232h).1          ; 2660 0 208 180 C43209
                                               ; 2663 from 2652 (DD0,208,180)
                                               ; 2663 from 2602 (DD0,208,180)
label_2663:     LB      A, #003h               ; 2663 0 208 180 7703
                                               ; 2665 from 25D4 (DD0,208,180)
label_2665:     MOV     DP, #0037ah            ; 2665 0 208 180 627A03
                STB     A, [DP]                ; 2668 0 208 180 D2
                MOV     DP, #00354h            ; 2669 0 208 180 625403
                SB      [DP].6                 ; 266C 0 208 180 C21E
                MOV     DP, #0037dh            ; 266E 0 208 180 627D03
                LB      A, #002h               ; 2671 0 208 180 7702
                STB     A, [DP]                ; 2673 0 208 180 D2
                MOV     DP, #00379h            ; 2674 0 208 180 627903
                LB      A, [DP]                ; 2677 0 208 180 F2
                ANDB    A, #01fh               ; 2678 0 208 180 D61F
                MOV     DP, #0037eh            ; 267A 0 208 180 627E03
                STB     A, [DP]                ; 267D 0 208 180 D2
                SJ      label_2684             ; 267E 0 208 180 CB04
                DB  000h,000h,000h,000h ; 2680
                                               ; 2684 from 267E (DD0,208,180)
label_2684:     STB     A, STBUF               ; 2684 0 208 180 D551
; ---- end factory body ----
                ENDIF
                ASSERT  $ == 02686h, "vcal_4 length changed"
                                               ; 2686 from 25AB (DD1,208,180)
                                               ; 2686 from 25B5 (DD1,208,180)
                                               ; 2686 from 2606 (DD0,208,180)
label_2686:     L       A, 0f4h                ; 2686 1 208 180 E5F4
                ST      A, IE                  ; 2688 1 208 180 D51A
                RB      PSWH.0                 ; 268A 1 208 180 A208
                LB      A, 0ceh                ; 268C 0 208 180 F5CE
                SUBB    A, #005h               ; 268E 0 208 180 A605
                JLT     label_2694             ; 2690 0 208 180 CA02
                STB     A, 0ceh                ; 2692 0 208 180 D5CE
                                               ; 2694 from 2690 (DD0,208,180)
label_2694:     SB      PSWH.0                 ; 2694 0 208 180 A218
                L       A, 0f2h                ; 2696 1 208 180 E5F2
                ST      A, IE                  ; 2698 1 208 180 D51A
                JGE     label_26d7             ; 269A 1 208 180 CD3B
                J       sys_config_routine_5f7d ; 269C 1 208 180 037D5F
