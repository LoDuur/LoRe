package updater

import "testing"

func TestIsNewer(t *testing.T) {
	cases := []struct {
		latest, current string
		want            bool
	}{
		{"2.1.0", "2.0.0", true},
		{"v2.0.1", "2.0.0", true},
		{"2.0.0", "2.0.0", false},
		{"1.9.9", "2.0.0", false},
		{"2.10.0", "2.9.0", true},
		{"2.1", "2.0.9", true},
		{"garbage", "2.0.0", false},
		{"2.0.0", "", false},
		{"2.0.0-beta", "1.0.0", false},
	}
	for _, tc := range cases {
		if got := IsNewer(tc.latest, tc.current); got != tc.want {
			t.Errorf("IsNewer(%q, %q) = %v, want %v", tc.latest, tc.current, got, tc.want)
		}
	}
}
