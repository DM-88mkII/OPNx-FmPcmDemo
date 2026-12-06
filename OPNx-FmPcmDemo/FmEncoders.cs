
namespace FmPcm
{
	enum ChannelPan
	{
		Both,
		Left,
		Right,
	}
	
	
	
	/// <summary>
	/// Base class for the FM "operator DAC" encoders.  Each channel gets its
	/// own mixed signal and writes it through the Total Level (TL) registers
	/// of all of that channel's operators.
	/// </summary>
	abstract class FmEncoder
	{
		protected const double VgmRate = 44100.0;
		protected const double PcmRate = 16000.0;
		protected const double TlStep = 0.75; // dB per TL step
		
		
		
		public abstract string Id { get; }
		public abstract string DisplayName { get; }
		public abstract int ChannelCount { get; }
		public virtual string VgmFamily => Id;
		public virtual bool SupportsPan => false;
		public virtual bool SupportsHiRes => false;
		public virtual int HiResChannelCount => ChannelCount;
		
		protected abstract uint Clock { get; }
		protected abstract int ClockOffset { get; }
		
		public uint VgmClock => Clock;
		public int VgmClockOffset => ClockOffset;
		public int VgmRunupSamples(ushort Runup) => GetRunupSamples(Runup);
		
		protected IReadOnlyDictionary<int, float[]> Signals = null!;
		protected IReadOnlyDictionary<int, ChannelPan> ChannelPans = null!;
		protected int[] SelectedChannels = Array.Empty<int>();
		protected bool NormalizeGain = true;
		protected bool HiRes;
		protected VgmWriter Vgm = null!;
		
		
		
		protected virtual int GetRunupSamples(ushort Runup) => 0;
		protected abstract void WriteSetup(ushort Runup);
		protected abstract void WriteFreeze();
		protected abstract void WriteSample(double TimeSeconds, int Index);
		protected virtual void ResetState() {}
		
		
		
		public byte[] Encode(IReadOnlyDictionary<int, float[]> ChannelSignals, IReadOnlyDictionary<int, ChannelPan> ChannelPans, ushort Runup, bool NormalizeGain, bool HiRes)
		{
			Signals = ChannelSignals;
			this.ChannelPans = ChannelPans;
			this.NormalizeGain = NormalizeGain;
			this.HiRes = HiRes;
			ResetState();
			SelectedChannels = ChannelSignals.Keys.OrderBy(Channel => Channel).ToArray();
			Vgm = new VgmWriter(Clock, ClockOffset);
			
			WriteSetup(Runup);
			Vgm.AddWait(GetRunupSamples(Runup));
			WriteFreeze();
			
			int MaxLength = ChannelSignals.Values.Select(Wav => Wav.Length).DefaultIfEmpty(0).Max();
			if (MaxLength == 0) return Vgm.Build();
			
			WriteSample(0.0, 0);
			
			long TotalTicks = (long)Math.Ceiling(MaxLength * VgmRate / PcmRate);
			long NextPcm = 1;
			
			for (long Tick = 0; Tick < TotalTicks; Tick++){
				Vgm.AddWait(1);
				
				long TickNumber = Tick + 1;
				while (NextPcm < MaxLength && (NextPcm * (long)VgmRate) <= (TickNumber * (long)PcmRate)){
					WriteSample(TickNumber / VgmRate, (int)NextPcm);
					NextPcm++;
				}
			}
			
			return Vgm.Build();
		}
		
		
		
		protected float Sample(int Channel, int Index)
			=> Sample(Signals[Channel], Index);
		
		protected ChannelPan PanOf(int Channel)
			=> ChannelPans.TryGetValue(Channel, out ChannelPan Pan)? Pan: ChannelPan.Both;
		
		protected static float Sample(float[] aWav, int Index)
			=> (Index < aWav.Length)? aWav[Index]: 0f;
		
		
		
		/// <summary>
		/// TL for a target amplitude.  <paramref name="Slots"/> coherent
		/// operators each with peak amplitude <paramref name="Available"/>
		/// are summed.
		/// </summary>
		protected static byte Tl(double Amplitude, double Slots, double Available, int MaxTl)
		{
			if (Amplitude <= 0.0 || Slots <= 0.0 || Available <= 0.0) return (byte)MaxTl;
			
			double Db = 20.0 * Math.Log10(Amplitude / (Slots * Available));
			int Value = (int)Math.Round(-Db / TlStep);
			return (byte)Math.Clamp(Value, 0, MaxTl);
		}
		
		protected static double Clamped(double Value) => Math.Clamp(Value, -1.0, 1.0);
		
		/// <summary>
		/// Greedy weighted quantizer. Maxima must be sorted from largest to
		/// smallest contribution. Each returned TL drives one operator slice.
		/// </summary>
		protected static void SliceTls(double Amplitude, ReadOnlySpan<double> Maxima, int MaxTl, Span<byte> Result)
		{
			double Remaining = Amplitude;
			
			for (int i = 0; i < Maxima.Length; i++){
				double Max = Maxima[i];
				double Q = (Max > 0.0)? Math.Clamp(Remaining / Max, 0.0, 1.0): 0.0;
				double Desired = Max * Q;
				double RawTl = (Desired > 0.0)? (-20.0 * Math.Log10(Desired) / TlStep): MaxTl;
				int Value = (Desired <= 0.0)? MaxTl: (int)((i == Maxima.Length - 1)? Math.Round(RawTl): Math.Ceiling(RawTl));
				Value = Math.Clamp(Value, 0, MaxTl);
				Result[i] = (byte)Value;
				
				double Actual = Math.Pow(10.0, (-Value * TlStep) / 20.0);
				Remaining = Math.Max(0.0, Remaining - Actual);
			}
		}
		
		protected static byte PanBitsOpn(ChannelPan Pan) => Pan switch {
			ChannelPan.Left => 0x80,
			ChannelPan.Right => 0x40,
			_ => 0xc0,
		};
		
		protected static byte PanBitsOpm(ChannelPan Pan) => Pan switch {
			ChannelPan.Left => 0x40,
			ChannelPan.Right => 0x80,
			_ => 0xc0,
		};
		
		protected static byte PanBitsOpl(ChannelPan Pan) => Pan switch {
			ChannelPan.Left => 0x10,
			ChannelPan.Right => 0x20,
			_ => 0x30,
		};
	}
	
	
	
	/// <summary>OPN family: 3 or 6 channels x 4 operators, phase frozen with fnum = 0.</summary>
	abstract class OpnEncoder : FmEncoder
	{
		static readonly int[] OpOffsets = { 0, 8, 4, 12 };
		
		protected abstract int Channels { get; }
		public override int ChannelCount => Channels;
		public override bool SupportsPan => HasPan;
		public override bool SupportsHiRes => true;
		protected abstract byte Command0 { get; }
		protected virtual byte Command1 => Command0;
		protected virtual bool HasPan => true;
		
		// One coherent operator pair per channel; the second pair stays muted.
		int Slots => NormalizeGain? SelectedChannels.Length: 1;
		static readonly double[] HiResWeights = { 8.0 / 9.0, 1.0 / 9.0 };
		readonly Dictionary<int, byte> LastTl = new();
		
		
		
		protected override int GetRunupSamples(ushort Runup) => Runup;
		protected override void ResetState() => LastTl.Clear();
		
		
		
		protected override void WriteSetup(ushort Runup)
		{
			foreach (int Ch in SelectedChannels){
				for (int Op = 0; Op < 4; Op++){
					WriteOp(Ch, Op, 0x30, 0x00); // DT1 & MT1
					WriteTl(Ch, Op, 0x7f); // TL
					WriteOp(Ch, Op, 0x50, 0x1f); // KS & AR
					WriteOp(Ch, Op, 0x60, 0x00); // AM & DR
					WriteOp(Ch, Op, 0x70, 0x00); // SR
					WriteOp(Ch, Op, 0x80, 0x0f); // SL & RR
					WriteOp(Ch, Op, 0x90, 0x00); // SSG-EG
				}
				
				WriteReg(Ch, 0xa4, 0x00); // block & fnum high
				WriteReg(Ch, 0xa0, 0x00); // fnum low
				WriteReg(Ch, 0xb0, 0x07); // FB & ALG = 7 (all operators are carriers)
				if (HasPan) WriteReg(Ch, 0xb4, PanBitsOpn(PanOf(Ch))); // hard L/R pan
				
				WriteKeyOn(Ch, true);
			}
			
			// Advance every operator from the phase reset by a different amount.
			// op1/op3 use 0x7f, op2/op4 use 0x3f; after the runup all operators
			// are frozen at approximately +90 / -90 degrees.
			foreach (int Ch in SelectedChannels){
				WriteReg(Ch, 0xa4, 0x30); // block 3
				WriteReg(Ch, 0xa0, 0x01); // fnum 1
				
				WriteOp(Ch, 0, 0x30, 0x7f);
				WriteOp(Ch, 1, 0x30, 0x3f);
				WriteOp(Ch, 2, 0x30, 0x7f);
				WriteOp(Ch, 3, 0x30, 0x3f);
			}
		}
		
		
		
		protected override void WriteFreeze()
		{
			foreach (int Ch in SelectedChannels){
				WriteReg(Ch, 0xa4, 0x00);
				WriteReg(Ch, 0xa0, 0x01);
				
				for (int Op = 0; Op < 4; Op++){
					WriteOp(Ch, Op, 0x30, 0x00);
				}
				
				WriteReg(Ch, 0xa4, 0x00);
				WriteReg(Ch, 0xa0, 0x00); // fnum = 0 freezes the phase
			}
		}
		
		
		
		protected override void WriteSample(double TimeSeconds, int Index)
		{
			double Scale = NormalizeGain? (1.0 / SelectedChannels.Length): 1.0;
			Span<byte> Tls = stackalloc byte[2];
			
			foreach (int Ch in SelectedChannels){
				double Value = Clamped(Sample(Ch, Index));
				bool Positive = Value >= 0.0;
				
				if (HiRes){
					SliceTls(Math.Abs(Value) * Scale, HiResWeights, 127, Tls);
					
					// op1/op3 = positive phase, op2/op4 = negative phase
					WriteTl(Ch, 0, Positive? Tls[0]: (byte)0x7f);
					WriteTl(Ch, 1, Positive? (byte)0x7f: Tls[0]);
					WriteTl(Ch, 2, Positive? Tls[1]: (byte)0x7f);
					WriteTl(Ch, 3, Positive? (byte)0x7f: Tls[1]);
				} else {
					byte TlValue = Tl(Math.Abs(Value), Slots, 1.0, 127);
					
					// op1 = positive phase, op2 = negative phase
					WriteTl(Ch, 0, Positive? TlValue: (byte)0x7f);
					WriteTl(Ch, 1, Positive? (byte)0x7f: TlValue);
				}
			}
		}
		
		
		
		static int PortOf(int Channel) => (Channel < 3)? 0: 1;
		static int ChannelInPort(int Channel) => Channel % 3;
		static int OpOffset(int Op) => OpOffsets[Op];
		
		
		
		void WriteReg(int Channel, byte Register, byte Value)
		{
			int Port = PortOf(Channel);
			int Ch = ChannelInPort(Channel);
			Vgm.Write((Port == 0)? Command0: Command1, (byte)(Register + Ch), Value);
		}
		
		void WriteOp(int Channel, int Op, byte Register, byte Value)
			=> WriteReg(Channel, (byte)(Register + OpOffset(Op)), Value);
		
		void WriteTl(int Channel, int Op, byte Value)
		{
			byte Register = (byte)(0x40 + OpOffset(Op));
			int Key = (Channel << 16) | Register;
			if (LastTl.TryGetValue(Key, out byte Last) && Last == Value) return;
			LastTl[Key] = Value;
			WriteReg(Channel, Register, Value);
		}
		
		void WriteKeyOn(int Channel, bool On)
		{
			int Port = PortOf(Channel);
			int Ch = ChannelInPort(Channel);
			byte Value = (byte)(Ch | (Port == 0? 0: 0x04) | (On? 0xf0: 0x00));
			Vgm.Write(Command0, 0x28, Value);
		}
	}
	
	
	
	sealed class Ym2612Encoder : OpnEncoder
	{
		public override string Id => "YM2612";
		public override string DisplayName => "YM2612 (OPN2)";
		protected override uint Clock => 7670454;
		protected override int ClockOffset => 0x2c;
		protected override int Channels => 6;
		protected override byte Command0 => 0x52;
		protected override byte Command1 => 0x53;
	}
	
	
	
	sealed class Ym2203Encoder : OpnEncoder
	{
		public override string Id => "YM2203";
		public override string DisplayName => "YM2203 (OPN)";
		protected override uint Clock => 3579545;
		protected override int ClockOffset => 0x44;
		protected override int Channels => 3;
		protected override byte Command0 => 0x55;
		protected override bool HasPan => false;
	}
	
	
	
	sealed class Ym2608Encoder : OpnEncoder
	{
		public override string Id => "YM2608";
		public override string DisplayName => "YM2608 (OPNA)";
		protected override uint Clock => 8000000;
		protected override int ClockOffset => 0x48;
		protected override int Channels => 6;
		protected override byte Command0 => 0x56;
		protected override byte Command1 => 0x57;
	}
	
	
	
	sealed class Ym2610Encoder : OpnEncoder
	{
		public override string Id => "YM2610";
		public override string DisplayName => "YM2610 (OPNB)";
		protected override uint Clock => 8000000;
		protected override int ClockOffset => 0x4c;
		protected override int Channels => 6;
		protected override byte Command0 => 0x58;
		protected override byte Command1 => 0x59;
	}
	
	
	
	sealed class Ym2610BEncoder : OpnEncoder
	{
		public override string Id => "YM2610B";
		public override string DisplayName => "YM2610B (OPNB)";
		public override string VgmFamily => "YM2610";
		protected override uint Clock => 0x80000000u | 8000000u;
		protected override int ClockOffset => 0x4c;
		protected override int Channels => 6;
		protected override byte Command0 => 0x58;
		protected override byte Command1 => 0x59;
	}
	
	
	
	/// <summary>YM2151 / OPM: 8 channels x 4 operators, four phase groups.</summary>
	sealed class Ym2151Encoder : FmEncoder
	{
		const int MaxChannels = 8;
		
		// Calibrated against the MAME OPM core: the operators are advanced to
		// 45/135/225/315 degrees by the runup, then all drift together at KC=0.
		const int RunupKc = 16;
		const int RunupSamples = 160;
		const double PhaseHz = 8.641;
		const double Phase0 = 0.1256;
		static readonly double[] PhaseOffsets = { 0.0, 0.2509, 0.5027, 0.7555 };
		
		
		
		public override string Id => "YM2151";
		public override string DisplayName => "YM2151 (OPM)";
		public override int ChannelCount => MaxChannels;
		public override bool SupportsPan => true;
		protected override uint Clock => 3579545;
		protected override int ClockOffset => 0x30;
		
		int Slots => NormalizeGain? SelectedChannels.Length: 1;
		readonly Dictionary<int, byte> LastTl = new();
		
		
		
		protected override int GetRunupSamples(ushort Runup) => RunupSamples;
		protected override void ResetState() => LastTl.Clear();
		
		
		
		protected override void WriteSetup(ushort Runup)
		{
			foreach (int Ch in SelectedChannels){
				Vgm.Write(0x54, (byte)(0x20 + Ch), (byte)(0x07 | PanBitsOpm(PanOf(Ch)))); // RL, FB 0, CON 7
				Vgm.Write(0x54, (byte)(0x28 + Ch), (byte)RunupKc);
				Vgm.Write(0x54, (byte)(0x30 + Ch), 0x00); // KF
				
				for (int Op = 0; Op < 4; Op++){
					int Offset = Op * 8 + Ch;
					Vgm.Write(0x54, (byte)(0x40 + Offset), (byte)(1 + (Op * 2))); // ML 1/3/5/7
					WriteTl(Ch, Op, 0x7f); // TL muted
					Vgm.Write(0x54, (byte)(0x80 + Offset), 0x1f); // AR max
					Vgm.Write(0x54, (byte)(0xa0 + Offset), 0x00); // D1R
					Vgm.Write(0x54, (byte)(0xc0 + Offset), 0x00); // D2R
					Vgm.Write(0x54, (byte)(0xe0 + Offset), 0x00); // D1L & RR
				}
				
				Vgm.Write(0x54, 0x08, (byte)(0x78 | Ch)); // key on all four
			}
		}
		
		
		
		protected override void WriteFreeze()
		{
			foreach (int Ch in SelectedChannels){
				Vgm.Write(0x54, (byte)(0x28 + Ch), 0x00); // KC = 0
				Vgm.Write(0x54, (byte)(0x30 + Ch), 0x00); // KF = 0
				
				for (int Op = 0; Op < 4; Op++){
					Vgm.Write(0x54, (byte)(0x40 + (Op * 8) + Ch), 0x00);
				}
			}
		}
		
		
		
		protected override void WriteSample(double TimeSeconds, int Index)
		{
			double Phase = (Phase0 + (PhaseHz * TimeSeconds)) % 1.0;
			Span<double> Sines = stackalloc double[4];
			for (int Op = 0; Op < 4; Op++){
				Sines[Op] = Math.Sin(2.0 * Math.PI * ((Phase + PhaseOffsets[Op]) % 1.0));
			}
			
			foreach (int Ch in SelectedChannels){
				WriteChannel(Ch, Clamped(Sample(Ch, Index)), Sines);
			}
		}
		
		
		
		void WriteChannel(int Channel, double Value, ReadOnlySpan<double> Sines)
		{
			double Amplitude = Math.Abs(Value);
			bool Positive = Value >= 0.0;
			int Selected = -1;
			double Available = 0.0;
			
			if (Amplitude > 0.0){
				for (int Op = 0; Op < 4; Op++){
					double Sine = Sines[Op];
					if (((Sine >= 0.0) == Positive) && (Math.Abs(Sine) > Available)){
						Available = Math.Abs(Sine);
						Selected = Op;
					}
				}
			}
			
			byte TlValue = Tl(Amplitude, Slots, Available, 127);
			
			for (int Op = 0; Op < 4; Op++){
				WriteTl(Channel, Op, (Op == Selected)? TlValue: (byte)0x7f);
			}
		}
		
		void WriteTl(int Channel, int Op, byte Value)
		{
			int Register = 0x60 + (Op * 8) + Channel;
			int Key = (Channel << 16) | Register;
			if (LastTl.TryGetValue(Key, out byte Last) && Last == Value) return;
			LastTl[Key] = Value;
			Vgm.Write(0x54, (byte)Register, Value);
		}
	}
	
	
	
	/// <summary>Common OPL / OPL2 / OPL3 encoder: 2 operators per channel, frozen phase.</summary>
	abstract class OplEncoder : FmEncoder
	{
		const int RunupSamples = 114; // fnum 0x3ff, block 1, ML 1/3
		const int MaxTl = 63;
		
		
		
		protected abstract int Channels { get; }
		public override int ChannelCount => Channels;
		public override bool SupportsPan => IsOpl3;
		protected abstract byte Command0 { get; }
		protected virtual byte Command1 => Command0;
		protected virtual bool IsOpl3 => false;
		
		int Slots => NormalizeGain? SelectedChannels.Length: 1;
		readonly Dictionary<int, byte> LastTl = new();
		
		
		
		protected override int GetRunupSamples(ushort Runup) => RunupSamples;
		protected override void ResetState() => LastTl.Clear();
		
		
		
		protected override void WriteSetup(ushort Runup)
		{
			if (IsOpl3){
				WritePort(1, 0x05, 0x01); // NEW = OPL3
				WritePort(1, 0x04, 0x00); // 4-op mode off
			}
			
			foreach (int Ch in SelectedChannels){
				int Local = Ch % 9;
				int Base = ((Local / 3) * 8) + (Local % 3);
				
				WriteReg(Ch, (byte)(0x20 + Base), 0x01);      // modulator ML 1
				WriteReg(Ch, (byte)(0x20 + Base + 3), 0x03);  // carrier ML 3
				WriteTl(Ch, (byte)(0x40 + Base), 0x3f);      // TL muted, KSL 0
				WriteTl(Ch, (byte)(0x40 + Base + 3), 0x3f);
				WriteReg(Ch, (byte)(0x60 + Base), 0xf0);      // AR max, DR 0
				WriteReg(Ch, (byte)(0x60 + Base + 3), 0xf0);
				WriteReg(Ch, (byte)(0x80 + Base), 0x00);      // SL 0, RR 0
				WriteReg(Ch, (byte)(0x80 + Base + 3), 0x00);
				byte PanBits = IsOpl3? PanBitsOpl(PanOf(Ch)): (byte)0x30;
				WriteReg(Ch, (byte)(0xc0 + Local), (byte)(0x01 | PanBits)); // FB 0, additive, L/R
				WriteReg(Ch, (byte)(0xa0 + Local), 0xff);     // fnum low
				WriteReg(Ch, (byte)(0xb0 + Local), 0x27);     // block 1, fnum high 3, key on
			}
		}
		
		
		
		protected override void WriteFreeze()
		{
			foreach (int Ch in SelectedChannels){
				int Local = Ch % 9;
				int Base = ((Local / 3) * 8) + (Local % 3);
				
				WriteReg(Ch, (byte)(0xa0 + Local), 0x00);
				WriteReg(Ch, (byte)(0xb0 + Local), 0x20); // fnum 0, key stays on
				WriteReg(Ch, (byte)(0x20 + Base), 0x00);  // ML 0
				WriteReg(Ch, (byte)(0x20 + Base + 3), 0x00);
			}
		}
		
		
		
		protected override void WriteSample(double TimeSeconds, int Index)
		{
			foreach (int Ch in SelectedChannels){
				int Local = Ch % 9;
				int Base = ((Local / 3) * 8) + (Local % 3);
				double Value = Clamped(Sample(Ch, Index));
				byte TlValue = Tl(Math.Abs(Value), Slots, 1.0, MaxTl);
				bool Positive = Value >= 0.0;
				
				// modulator = positive phase, carrier = negative phase
				WriteTl(Ch, (byte)(0x40 + Base), Positive? TlValue: (byte)0x3f);
				WriteTl(Ch, (byte)(0x40 + Base + 3), Positive? (byte)0x3f: TlValue);
			}
		}
		
		
		
		protected abstract void WritePort(int Port, byte Register, byte Value);
		
		void WriteTl(int Channel, byte Register, byte Value)
		{
			int Key = (Channel << 16) | Register;
			if (LastTl.TryGetValue(Key, out byte Last) && Last == Value) return;
			LastTl[Key] = Value;
			WriteReg(Channel, Register, Value);
		}
		
		void WriteReg(int Channel, byte Register, byte Value)
		{
			if (!IsOpl3){
				WritePort(0, Register, Value);
				return;
			}
			
			WritePort(Channel / 9, Register, Value);
		}
	}
	
	
	
	sealed class Ym3812Encoder : OplEncoder
	{
		public override string Id => "YM3812";
		public override string DisplayName => "YM3812 (OPL2)";
		protected override uint Clock => 3579545;
		protected override int ClockOffset => 0x50;
		protected override int Channels => 9;
		protected override byte Command0 => 0x5a;
		protected override void WritePort(int Port, byte Register, byte Value)
			=> Vgm.Write(Command0, Register, Value);
	}
	
	
	
	sealed class Ym3526Encoder : OplEncoder
	{
		public override string Id => "YM3526";
		public override string DisplayName => "YM3526 (OPL)";
		protected override uint Clock => 3579545;
		protected override int ClockOffset => 0x54;
		protected override int Channels => 9;
		protected override byte Command0 => 0x5b;
		protected override void WritePort(int Port, byte Register, byte Value)
			=> Vgm.Write(Command0, Register, Value);
	}
	
	
	
	sealed class Y8950Encoder : OplEncoder
	{
		public override string Id => "Y8950";
		public override string DisplayName => "Y8950 (OPL + ADPCM)";
		protected override uint Clock => 3579545;
		protected override int ClockOffset => 0x58;
		protected override int Channels => 9;
		protected override byte Command0 => 0x5c;
		protected override void WritePort(int Port, byte Register, byte Value)
			=> Vgm.Write(Command0, Register, Value);
	}
	
	
	
	sealed class Ymf262Encoder : OplEncoder
	{
		public override string Id => "YMF262";
		public override string DisplayName => "YMF262 (OPL3)";
		protected override uint Clock => 14318180;
		protected override int ClockOffset => 0x5c;
		protected override int Channels => 18;
		protected override byte Command0 => 0x5e;
		protected override byte Command1 => 0x5f;
		protected override bool IsOpl3 => true;
		protected override void WritePort(int Port, byte Register, byte Value)
			=> Vgm.Write((Port == 0)? Command0: Command1, Register, Value);
	}
	
	
	
	sealed class Ymf278BEncoder : OplEncoder
	{
		public override string Id => "YMF278B";
		public override string DisplayName => "YMF278B (OPL4)";
		protected override uint Clock => 33868800;
		protected override int ClockOffset => 0x60;
		protected override int Channels => 18;
		protected override byte Command0 => 0xd0;
		protected override bool IsOpl3 => true;
		protected override void WritePort(int Port, byte Register, byte Value)
			=> Vgm.Write4(Command0, (byte)Port, Register, Value);
	}
}
