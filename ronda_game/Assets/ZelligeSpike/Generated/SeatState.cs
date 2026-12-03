// 
// THIS FILE HAS BEEN GENERATED AUTOMATICALLY
// DO NOT CHANGE IT MANUALLY UNLESS YOU KNOW WHAT YOU'RE DOING
// 
// GENERATED USING @colyseus/schema 5.0.51
// 

namespace Zellige.Spike.Generated {
	public partial class SeatState : global::Colyseus.Schema.Schema {
#if UNITY_5_3_OR_NEWER
		[global::UnityEngine.Scripting.Preserve]
#endif
		public SeatState() { }

		[global::Colyseus.Schema.Type(0, "uint8")]
		public byte seat = 0;

		[global::Colyseus.Schema.Type(1, "string")]
		public string displayName = "";

		[global::Colyseus.Schema.Type(2, "boolean")]
		public bool connected = false;

		[global::Colyseus.Schema.Type(3, "boolean")]
		public bool ready = false;
	}
}
