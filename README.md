# OPNx-FmPcmDemo

FM音源のオペレータをDACとして使うPCM再生デモです。PCMチャンネルを使わず、FMチャンネルのTL（Total Level）を16kHzで更新することで音声を再生します。

## 使い方

`FmPcm.exe` と同じディレクトリに、以下の16kHz/32bitFloat/モノラルのWAVファイルを置いて実行します。

- `16KHz32bitFloatMonoA.wav`
- `16KHz32bitFloatMonoB.wav`

引数なしで実行すると、対応するすべてのチップ向けVGMを出力します。

```
FmPcm.exe
```

出力ファイル:

| ファイル | チップ | FMチャンネル |
|---|---|---|
| `FmPcmDemo.vgm` / `FmPcmDemo_YM2612.vgm` | YM2612 (OPN2) | 6 |
| `FmPcmDemo_YM2203.vgm` | YM2203 (OPN) | 3 |
| `FmPcmDemo_YM2608.vgm` | YM2608 (OPNA) | 6 |
| `FmPcmDemo_YM2610.vgm` | YM2610 (OPNB) | 6 |
| `FmPcmDemo_YM2610B.vgm` | YM2610B (OPNB) | 6 |
| `FmPcmDemo_YM2151.vgm` | YM2151 (OPM) | 8 |
| `FmPcmDemo_YM3812.vgm` | YM3812 (OPL2) | 9 |
| `FmPcmDemo_YM3526.vgm` | YM3526 (OPL) | 9 |
| `FmPcmDemo_Y8950.vgm` | Y8950 (OPL + ADPCM) | 9 |
| `FmPcmDemo_YMF262.vgm` | YMF262 (OPL3) | 18 |
| `FmPcmDemo_YMF278B.vgm` | YMF278B (OPL4, FM部のみ) | 18 |

`FmPcmDemo.vgm` は従来との互換用で、YM2612版と同じ内容です。

## チップの選択

第1引数にチップ名を指定すると、そのチップのみ出力します。

```
FmPcm.exe ym2612
FmPcm.exe ym2203
FmPcm.exe ym2608
FmPcm.exe ym2610
FmPcm.exe ym2610b
FmPcm.exe ym2151
FmPcm.exe ym3812
FmPcm.exe ym3526
FmPcm.exe y8950
FmPcm.exe ymf262
FmPcm.exe ymf278b
```

エイリアス: `opn2`, `opn`, `opna`, `opnb`, `opm`, `opl`, `opl2`, `opl3`, `opl4`。

第2引数（OPN系: YM2612/YM2203/YM2608/YM2610/YM2610Bのみ有効）で、位相調整用の待ちサンプル数を変更できます。省略時は900です。

```
FmPcm.exe ym2612 900
```

## 仕組み

- 各チップのFMオペレータを加算合成（OPN系/OPMはALG=7、OPL系はCNT=1）に設定します。
- オペレータの位相を位相調整用の短いランナップで+90度/-90度（OPMは45/135/225/315度）に合わせ、OPN系/OPL系はfnum=0で固定します。
- 16kHzの各PCMサンプルごとに、全FMチャンネルのTLを更新します。正負は+90度側/-90度側のオペレータを切り替えて表現します。
- 複数チャンネルを並列に使うため、TLにはチャンネル数分のゲイン補正を加えています。
- OPMは位相を完全に固定できないため、8.641Hzの残留ドリフトを位相追跡してTLを補正します。位相定数はMAME OPMコアで調整しているため、別のOPMコアでは僅かに音量が変動する場合があります。
- YMF278BはOPL4のFM部（OPL3互換、18チャンネル）のみを使用し、ウェーブテーブル部は使用しません。

## 検証

`vgm2wav` および VGMPlay 0.51 で、全チップの出力に440Hz/660Hzの入力成分が確認できることを確認済みです。
