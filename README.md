# OPNx-FmPcmDemo

FM音源のオペレータをDACとして使うPCM再生デモです。PCMチャンネルを使わず、FMチャンネルのTL（Total Level）を16kHzで更新することで音声を再生します。

## ビルド

```text
dotnet build -c Release
```

## 使い方

引数なしで実行すると使い方を表示します。入力ファイルは必須です。

```text
FmPcm -c <chip> [-ch <n>] <file> [file...]
FmPcm -c <chip> -ch <n> <file> [file...] [-ch <m> <file>...]
FmPcm -c <chip> ... -c <chip> ... -o <out.vgm>
FmPcm -c <chip> -o <out.vgm> <file> [file...]
```

### 入力ファイル

WAV（PCM / IEEE Float）を読み込みます。ビット深度は8/16/24/32-bit PCM、32/64-bit Floatに対応し、任意のサンプルレート・チャンネル数を受け付けます。内部で16kHzモノラルにダウンミックス／リサンプルします。

```text
FmPcm -c ym2612 -ch 0 sample.wav
FmPcm -c ym2151 -ch 0 a.wav b.wav
FmPcm -c ymf262 -ch 3 -o out.vgm sample24bit.wav
```

### チャンネル指定

`-ch` / `--channel` は0始まりのFMチャンネル番号です。直後の入力ファイルがそのチャンネルに割り当てられます。`-ch` を繰り返すと複数チャンネルへ振り分けられます。

```text
FmPcm -c ym2151 -ch 0 a.wav -ch 1 b.wav
FmPcm -c ym2612 -ch 0 mix1.wav mix2.wav mix3.wav
```

同じチャンネルに複数のファイルを指定した場合は、それらを平均して1本の信号にミックスします。

`-ch` を省略した場合は、全入力ファイルをミックスして対象チップの全FMチャンネルへ送ります。

```text
FmPcm -c ym2612 a.wav b.wav
FmPcm -c all a.wav
```

`-ch` を使う場合、すべての入力ファイルをいずれかのチャンネルグループに含める必要があります。

### 複数チップ / デュアルチップ

`-c` を繰り返すと、複数のチップセクションを1つのVGMにまとめます。各セクションは独自の `-ch` グループを持てます。

```text
FmPcm -c ym2612 -ch 0 a.wav -c ym2151 -ch 0 b.wav -o multi.vgm
```

同じチップを2回指定すると、VGMのデュアルチップモード（ヘッダのクロックbit 30）になります。2回目以降の同一チップは2個目までを使用し、3個目以降のセクションとチャンネル割り当ては無視されます。

```text
FmPcm -c ym2612 -ch 0 a.wav -c ym2612 -ch 0 b.wav -o dual.vgm
```

YM2610とYM2610Bは同じVGMチップとして扱います。どちらかが含まれる場合はBモードbit（bit 31）を設定します。

`-c all` は全チップを1つのVGMにまとめます。YM2610系は2インスタンス（デュアル）として出力されます。

### オプション

| オプション | 説明 |
|---|---|
| `-c`, `--chip <name>` | チップセクションを追加（省略時: `ym2612`） |
| `-ch`, `--channel <n>` | 後続の入力ファイルをFMチャンネル `n` に割り当てる |
| `-i`, `--input <file>` | 入力ファイルを追加（現在の `-ch` グループに従う） |
| `-o`, `--output <file>` | 出力VGMパス |
| `--runup <n>` | OPN系の位相調整サンプル数（省略時: 900） |
| `--no-normalize` | ファイル数・チャンネル数による音量補正を無効化（クリップする場合あり） |
| `-h`, `--help` | 使い方を表示 |

### 対応チップ

| チップ | FMチャンネル |
|---|---:|
| YM2612 (OPN2) | 6 |
| YM2203 (OPN) | 3 |
| YM2608 (OPNA) | 6 |
| YM2610 (OPNB) | 6 |
| YM2610B (OPNB) | 6 |
| YM2151 (OPM) | 8 |
| YM3812 (OPL2) | 9 |
| YM3526 (OPL) | 9 |
| Y8950 (OPL + ADPCM) | 9 |
| YMF262 (OPL3) | 18 |
| YMF278B (OPL4, FM部のみ) | 18 |

`-c all` で全チップを1つのVGMにまとめます。エイリアス: `opn2`, `opn`, `opna`, `opnb`, `opm`, `opl`, `opl2`, `opl3`, `opl4`。

### 出力ファイル名

`-o` を指定しない場合、以下の形式になります。

単一チップ:

```text
FmPcmDemo_<chip>_<channels>.vgm
```

`<channels>` は `all`、`ch0`、`ch0-3`、`ch0_2` のいずれかです。

複数チップ:

```text
FmPcmDemo_<chip1>+<chip2>.vgm      (3チップまで)
FmPcmDemo_<chip>_x2.vgm            (同一チップ2個)
FmPcmDemo_multi.vgm                (4チップ以上)
```

## 仕組み

- 各チップのFMオペレータを加算合成（OPN系/OPMはALG=7、OPL系はCNT=1）に設定します。
- オペレータの位相を位相調整用の短いランナップで+90度/-90度（OPMは45/135/225/315度）に合わせ、OPN系/OPL系はfnum=0で固定します。
- 16kHzの各PCMサンプルごとに、各FMチャンネルのTLを更新します。正負は+90度側/-90度側のオペレータを切り替えて表現します。
- 同じTL値が連続する場合はVGMへの書き込みを省略します。無音や直流では出力が大幅に小さくなります。
- 連続する待ちは可能な限り1つのwaitコマンドにまとめます（65535サンプルを超える場合のみ分割）。
- 複数チャンネルを並列に使うため、TLにはチャンネル数分のゲイン補正を加えています。`--no-normalize` で無効化できます。
- 複数のチップセクションは1つのVGMに合成されます。同一チップ2個はデュアルチップモード、YM2610/YM2610Bは同一チップとしてBモードbitを設定します。
- OPMは位相を完全に固定できないため、8.641Hzの残留ドリフトを位相追跡してTLを補正します。位相定数はMAME OPMコアで調整しているため、別のOPMコアでは僅かに音量が変動する場合があります。
- YMF278BはOPL4のFM部（OPL3互換、18チャンネル）のみを使用し、ウェーブテーブル部は使用しません。

## 検証

`vgm2wav` および VGMPlay 0.51 で、全チップの出力に入力音の成分が確認できることを確認済みです。
