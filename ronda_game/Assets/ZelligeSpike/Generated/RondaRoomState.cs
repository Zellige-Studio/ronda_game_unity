// 
// THIS FILE HAS BEEN GENERATED AUTOMATICALLY
// DO NOT CHANGE IT MANUALLY UNLESS YOU KNOW WHAT YOU'RE DOING
// 
// GENERATED USING @colyseus/schema 5.0.51
// 

namespace Zellige.Spike.Generated {
	public partial class RondaRoomState : global::Colyseus.Schema.Schema {
#if UNITY_5_3_OR_NEWER
		[global::UnityEngine.Scripting.Preserve]
#endif
		public RondaRoomState() { }

		[global::Colyseus.Schema.Type(0, "string")]
		public string phase = "Waiting";

		[global::Colyseus.Schema.Type(1, "string")]
		public string visibility = "public";

		[global::Colyseus.Schema.Type(2, "uint8")]
		public byte seatCount = 0;

		[global::Colyseus.Schema.Type(3, "uint32")]
		public uint rosterVersion = 0;

		[global::Colyseus.Schema.Type(4, "uint16")]
		public ushort rulesetVersion = 0;

		[global::Colyseus.Schema.Type(5, "array", typeof(global::Colyseus.Schema.ArraySchema<SeatState>))]
		public global::Colyseus.Schema.ArraySchema<SeatState> seats = new global::Colyseus.Schema.ArraySchema<SeatState>();
	}
}
