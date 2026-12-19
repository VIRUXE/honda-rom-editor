; features/dtc_freeze_frame.asm — stock routine at 0x54AB, 90 bytes, single entry (CAL), ends in RT.
; FEATURE_DTC_FREEZE_FRAME = 0 replaces it with RT + padding so nothing else moves.
                ASSERT  $ == 054ABh, "dtc_diag_subroutine_54ab moved"
DTC_FF_LEN      EQU     05Ah
                IF FEATURE_DTC_FREEZE_FRAME
; ---- stock body (verbatim from the listing, build/base.asm, 0x54AB-0x5504) ----
                                               ; 54AB from 23A7 (DD0,208,???)
                                               ; 54AB from 4A79 (DD0,208,180)
dtc_diag_subroutine_54ab: MOV     DP, #00340h            ; 54AB 0 208 ??? 624003
                LB      A, [DP]                ; 54AE 0 208 ??? F2
                JNE     label_5504             ; 54AF 0 208 ??? CE53
                LB      A, r1                  ; 54B1 0 208 ??? 79
                ROLB    A                      ; 54B2 0 208 ??? 33
                MB      C, off(0021dh).0       ; 54B3 0 208 ??? C41D28
                RORB    A                      ; 54B6 0 208 ??? 43
                STB     A, [DP]                ; 54B7 0 208 ??? D2
                INC     DP                     ; 54B8 0 208 ??? 72
                LB      A, 0b4h                ; 54B9 0 208 ??? F5B4
                STB     A, [DP]                ; 54BB 0 208 ??? D2
                INC     DP                     ; 54BC 0 208 ??? 72
                L       A, 0ach                ; 54BD 1 208 ??? E5AC
                SWAP                           ; 54BF 1 208 ??? 83
                ST      A, [DP]                ; 54C0 1 208 ??? D2
                INC     DP                     ; 54C1 1 208 ??? 72
                INC     DP                     ; 54C2 1 208 ??? 72
                MOV     X1, #003c8h            ; 54C3 1 208 ??? 60C803
                LB      A, 00000h[X1]          ; 54C6 0 208 ??? F00000
                STB     A, [DP]                ; 54C9 0 208 ??? D2
                INC     DP                     ; 54CA 0 208 ??? 72
                MOV     X1, #003c0h            ; 54CB 0 208 ??? 60C003
                LB      A, 00000h[X1]          ; 54CE 0 208 ??? F00000
                STB     A, [DP]                ; 54D1 0 208 ??? D2
                INC     DP                     ; 54D2 0 208 ??? 72
                LB      A, 0a3h                ; 54D3 0 208 ??? F5A3
                STB     A, [DP]                ; 54D5 0 208 ??? D2
                INC     DP                     ; 54D6 0 208 ??? 72
                MOV     X1, #003c1h            ; 54D7 0 208 ??? 60C103
                LB      A, 00000h[X1]          ; 54DA 0 208 ??? F00000
                STB     A, [DP]                ; 54DD 0 208 ??? D2
                INC     DP                     ; 54DE 0 208 ??? 72
                MOV     X1, #00392h            ; 54DF 0 208 ??? 609203
                LB      A, 00000h[X1]          ; 54E2 0 208 ??? F00000
                STB     A, [DP]                ; 54E5 0 208 ??? D2
                INC     DP                     ; 54E6 0 208 ??? 72
                LB      A, 0c3h                ; 54E7 0 208 ??? F5C3
                STB     A, [DP]                ; 54E9 0 208 ??? D2
                INC     DP                     ; 54EA 0 208 ??? 72
                MOV     X1, #003d4h            ; 54EB 0 208 ??? 60D403
                L       A, 00000h[X1]          ; 54EE 1 208 ??? E00000
                SWAP                           ; 54F1 1 208 ??? 83
                ST      A, [DP]                ; 54F2 1 208 ??? D2
                INC     DP                     ; 54F3 1 208 ??? 72
                INC     DP                     ; 54F4 1 208 ??? 72
                LB      A, 0c2h                ; 54F5 0 208 ??? F5C2
                STB     A, [DP]                ; 54F7 0 208 ??? D2
                INC     DP                     ; 54F8 0 208 ??? 72
                LB      A, (0ffc8h-0ffffh)[USP] ; 54F9 0 208 ??? F3C9
                STB     A, [DP]                ; 54FB 0 208 ??? D2
                INC     DP                     ; 54FC 0 208 ??? 72
                LB      A, 0cdh                ; 54FD 0 208 ??? F5CD
                STB     A, [DP]                ; 54FF 0 208 ??? D2
                INC     DP                     ; 5500 0 208 ??? 72
                LB      A, off(002f5h)         ; 5501 0 208 ??? F4F5
                STB     A, [DP]                ; 5503 0 208 ??? D2
                                               ; 5504 from 54AF (DD0,208,???)
label_5504:     RT                             ; 5504 0 208 ??? 01
; ---- end stock body ----
                ELSE
dtc_diag_subroutine_54ab:
                RT
                DS      DTC_FF_LEN - 1, 0FFh
                ENDIF
                ASSERT  $ == 054ABh + DTC_FF_LEN, "dtc_diag_subroutine_54ab length changed"
