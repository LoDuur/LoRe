package publish

import "testing"

func TestParseAudioQuota(t *testing.T) {
	quota, err := parseAudioQuota([]byte(`{"quotas":[{"duration":"Month","usage":3,"capacity":10,"expirationTime":"2026-12-06T04:12:30.123Z"}]}`))
	if err != nil {
		t.Fatal(err)
	}
	if quota.Usage != 3 || quota.Capacity != 10 {
		t.Fatalf("unexpected quota %+v", quota)
	}
	if quota.ExpirationTime == nil || quota.ExpirationTime.Day() != 6 {
		t.Fatalf("unexpected expiration %v", quota.ExpirationTime)
	}

	if _, err := parseAudioQuota([]byte(`{"quotas":[]}`)); err == nil {
		t.Fatal("empty quotas should fail")
	}
	if _, err := parseAudioQuota([]byte(`not json`)); err == nil {
		t.Fatal("invalid json should fail")
	}
}
