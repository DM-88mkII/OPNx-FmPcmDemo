
namespace FmPcm
{
	/// <summary>
	/// OPL3/OPL4 high-resolution mode using 4-op algorithm 3. Each signal uses
	/// one positive and one negative 4-op group, giving three weighted carriers
	/// per sign at the cost of four normal channels.
	/// </summary>
	abstract class Opl4OpEncoder : FmEncoder
	{
		const int RunupSamples = 114;
		const int MaxTl = 63;
		const int HiResChannels = 3;
		
		static readonly double[] Weights = { 64.0 / 73.0, 8.0 / 73.0, 1.0 / 73.0 };
		static readonly int[] PositiveBases = { 0, 2, 10 };
		static readonly int[] NegativeBases = { 1, 9, 11 };
		
		readonly Dictionary<int, byte> LastTl = new();
		
		
		
		public override int ChannelCount => HiResChannels;
		public override int HiResChannelCount => HiResChannels;
		public override bool SupportsPan => true;
		public override bool SupportsHiRes => true;
		
		
		
		protected abstract byte Command0 { get; }
		protected abstract byte Command1 { get; }
		protected abstract void WritePort(int Port, byte Register, byte Value);
		
		
		
		protected override int GetRunupSamples(ushort Runup) => RunupSamples;
		protected override void ResetState() => LastTl.Clear();
		
		
		
		protected override void WriteSetup(ushort Runup)
		{
			WritePort(1, 0x05, 0x01); // NEW = OPL3
			WritePort(1, 0x04, 0x3f); // enable all six 4-op groups
			
			foreach (int Slot in SelectedChannels){
				ChannelPan Pan = PanOf(Slot);
				InitPair(PositiveBases[Slot], Pan, true);
				InitPair(NegativeBases[Slot], Pan, false);
			}
		}
		
		
		
		protected override void WriteFreeze()
		{
			foreach (int Slot in SelectedChannels){
				FreezePair(PositiveBases[Slot]);
				FreezePair(NegativeBases[Slot]);
			}
		}
		
		
		
		protected override void WriteSample(double TimeSeconds, int Index)
		{
			double Scale = NormalizeGain? (1.0 / SelectedChannels.Length): 1.0;
			Span<byte> Tls = stackalloc byte[3];
			
			foreach (int Slot in SelectedChannels){
				double Value = Clamped(Sample(Slot, Index));
				bool Positive = Value >= 0.0;
				
				SliceTls(Math.Abs(Value) * Scale, Weights, MaxTl, Tls);
				
				if (Positive){
					WriteCarriers(PositiveBases[Slot], Tls);
					MuteCarriers(NegativeBases[Slot]);
				} else {
					MuteCarriers(PositiveBases[Slot]);
					WriteCarriers(NegativeBases[Slot], Tls);
				}
			}
		}
		
		
		
		void InitPair(int A, ChannelPan Pan, bool Positive)
		{
			int B = A + 3;
			int BaseA = BaseOf(A);
			int BaseB = BaseOf(B);
			byte PanValue = PanBitsOpl(Pan);
			
			// A.mod, B.mod and B.car are the three carriers. A.car is the
			// modulator and stays muted.
			WriteReg(A, (byte)(0x20 + BaseA), (byte)(Positive? 0x01: 0x03));
			WriteReg(A, (byte)(0x20 + BaseA + 3), 0x00);
			WriteReg(B, (byte)(0x20 + BaseB), (byte)(Positive? 0x01: 0x03));
			WriteReg(B, (byte)(0x20 + BaseB + 3), (byte)(Positive? 0x01: 0x03));
			
			WriteTl(A, (byte)(0x40 + BaseA), 0x3f);
			WriteTl(A, (byte)(0x40 + BaseA + 3), 0x3f);
			WriteTl(B, (byte)(0x40 + BaseB), 0x3f);
			WriteTl(B, (byte)(0x40 + BaseB + 3), 0x3f);
			
			WriteReg(A, (byte)(0x60 + BaseA), 0xf0);
			WriteReg(A, (byte)(0x60 + BaseA + 3), 0xf0);
			WriteReg(B, (byte)(0x60 + BaseB), 0xf0);
			WriteReg(B, (byte)(0x60 + BaseB + 3), 0xf0);
			
			WriteReg(A, (byte)(0x80 + BaseA), 0x00);
			WriteReg(A, (byte)(0x80 + BaseA + 3), 0x00);
			WriteReg(B, (byte)(0x80 + BaseB), 0x00);
			WriteReg(B, (byte)(0x80 + BaseB + 3), 0x00);
			
			// CON = 1 on both channels selects 4-op algorithm 3.
			WriteReg(A, (byte)(0xc0 + (A % 9)), (byte)(0x01 | PanValue));
			WriteReg(B, (byte)(0xc0 + (B % 9)), (byte)(0x01 | PanValue));
			
			WriteReg(A, (byte)(0xa0 + (A % 9)), 0xff);
			WriteReg(B, (byte)(0xa0 + (B % 9)), 0xff);
			WriteReg(A, (byte)(0xb0 + (A % 9)), 0x27);
			WriteReg(B, (byte)(0xb0 + (B % 9)), 0x27);
		}
		
		
		
		void FreezePair(int A)
		{
			int B = A + 3;
			int BaseA = BaseOf(A);
			int BaseB = BaseOf(B);
			
			foreach (int Ch in new[] { A, B }){
				int Local = Ch % 9;
				WriteReg(Ch, (byte)(0xa0 + Local), 0x00);
				WriteReg(Ch, (byte)(0xb0 + Local), 0x20);
			}
			
			WriteReg(A, (byte)(0x20 + BaseA), 0x00);
			WriteReg(A, (byte)(0x20 + BaseA + 3), 0x00);
			WriteReg(B, (byte)(0x20 + BaseB), 0x00);
			WriteReg(B, (byte)(0x20 + BaseB + 3), 0x00);
		}
		
		
		
		void WriteCarriers(int A, ReadOnlySpan<byte> Tls)
		{
			int B = A + 3;
			WriteTl(A, (byte)(0x40 + BaseOf(A)), Tls[0]);
			WriteTl(B, (byte)(0x40 + BaseOf(B)), Tls[1]);
			WriteTl(B, (byte)(0x40 + BaseOf(B) + 3), Tls[2]);
		}
		
		void MuteCarriers(int A)
		{
			int B = A + 3;
			WriteTl(A, (byte)(0x40 + BaseOf(A)), 0x3f);
			WriteTl(B, (byte)(0x40 + BaseOf(B)), 0x3f);
			WriteTl(B, (byte)(0x40 + BaseOf(B) + 3), 0x3f);
		}
		
		
		
		static int BaseOf(int Channel)
		{
			int Local = Channel % 9;
			return ((Local / 3) * 8) + (Local % 3);
		}
		
		void WriteTl(int Channel, byte Register, byte Value)
		{
			int Key = (Channel << 16) | Register;
			if (LastTl.TryGetValue(Key, out byte Last) && Last == Value) return;
			LastTl[Key] = Value;
			WriteReg(Channel, Register, Value);
		}
		
		void WriteReg(int Channel, byte Register, byte Value)
			=> WritePort(Channel / 9, Register, Value);
	}
	
	
	
	sealed class Ymf262HiResEncoder : Opl4OpEncoder
	{
		public override string Id => "YMF262";
		public override string DisplayName => "YMF262 (OPL3, 4-op hi-res)";
		protected override uint Clock => 14318180;
		protected override int ClockOffset => 0x5c;
		protected override byte Command0 => 0x5e;
		protected override byte Command1 => 0x5f;
		protected override void WritePort(int Port, byte Register, byte Value)
			=> Vgm.Write((Port == 0)? Command0: Command1, Register, Value);
	}
	
	
	
	sealed class Ymf278BHiResEncoder : Opl4OpEncoder
	{
		public override string Id => "YMF278B";
		public override string DisplayName => "YMF278B (OPL4, 4-op hi-res)";
		protected override uint Clock => 33868800;
		protected override int ClockOffset => 0x60;
		protected override byte Command0 => 0xd0;
		protected override byte Command1 => 0xd0;
		protected override void WritePort(int Port, byte Register, byte Value)
			=> Vgm.Write4(Command0, (byte)Port, Register, Value);
	}
}
