package main

import (
	"context"
	"errors"
	"github.com/beeper/line/pkg/line"
	"sync"
	"sync/atomic"
	"testing"
	"time"
)

func TestAccountGate(t *testing.T) {
	for _, tc := range []struct {
		err  error
		p    *line.Profile
		want string
	}{
		{nil, &line.Profile{Mid: "same"}, "VERIFIED"},
		{nil, nil, "PROFILE_UNAVAILABLE"},
		{nil, &line.Profile{Mid: "different"}, "PROFILE_MISMATCH"},
		{&line.TalkExceptionError{Code: 119}, nil, "REFRESH_REQUIRED"},
		{&line.RefreshExceptionError{ErrorCode: 1000}, nil, "SESSION_LOGGED_OUT"},
		{context.DeadlineExceeded, nil, "NETWORK_UNAVAILABLE"},
		{&line.HTTPError{StatusCode: 429}, nil, "RATE_LIMITED"},
		{&line.HTTPError{StatusCode: 503}, nil, "SERVICE_UNAVAILABLE"},
		{errors.New("synthetic failure"), nil, "PROFILE_UNAVAILABLE"},
	} {
		if got := profileStatus(tc.err, tc.p, "same"); got != tc.want {
			t.Fatal(got)
		}
	}
}
func TestRefreshGate(t *testing.T) {
	never := func(a, b string) (*line.TokenV3IssueResult, error) { t.Fatal("unexpected exchange"); return nil, nil }
	noCommit := func(session) error { t.Fatal("unexpected write"); return nil }
	prior := session{Self: "same", Access: "old", Keys: map[string]string{"1": "old-sealing"}}
	for _, state := range []string{"VERIFIED", "SESSION_LOGGED_OUT", "PROFILE_MISMATCH", "NETWORK_UNAVAILABLE", "REFRESH_REQUIRED"} {
		_, out := authenticate(prior, func(string) string { return state }, never, noCommit)
		if state == "REFRESH_REQUIRED" {
			state = "REPAIR_LOGIN"
		}
		if out != state {
			t.Fatal(out)
		}
	}
	prior.Refresh = "old-refresh"
	for _, rotated := range []string{"", "next-refresh"} {
		writes := 0
		checks := 0
		renew := 0
		next, status := authenticate(prior, func(s string) string {
			checks++
			if s == "old" {
				return "REFRESH_REQUIRED"
			}
			if s != "new" {
				t.Fatal("bad credential selection")
			}
			return "VERIFIED"
		}, func(a, b string) (*line.TokenV3IssueResult, error) {
			renew++
			if a != prior.Access || b != prior.Refresh {
				t.Fatal("wrong source")
			}
			return &line.TokenV3IssueResult{AccessToken: "new", RefreshToken: rotated}, nil
		}, func(s session) error {
			writes++
			if s.Self != prior.Self || s.Keys["1"] != prior.Keys["1"] || (writes == 1) != (s.Pending != nil) {
				t.Fatal("bad checkpoint")
			}
			return nil
		})
		if rotated == "" {
			rotated = prior.Refresh
		}
		if status != "VERIFIED" || renew != 1 || writes != 2 || checks != 2 || next.Access != "new" || next.Refresh != rotated || next.Pending != nil {
			t.Fatal(status)
		}
	}
}
func TestRenewalRecovery(t *testing.T) {
	t.Setenv("LOCALAPPDATA", t.TempDir())
	old := session{Self: "self", Access: "old", Refresh: "refresh", Keys: map[string]string{"1": "fixture"}}
	saveLocal := func(s session) error { return save("session", s) }
	exchange := func(a, b string) (*line.TokenV3IssueResult, error) {
		return &line.TokenV3IssueResult{AccessToken: "new", RefreshToken: "rotated"}, nil
	}
	check := func(a string) string {
		if a == "old" {
			return "REFRESH_REQUIRED"
		}
		return "NETWORK_UNAVAILABLE"
	}
	_, out := authenticate(old, check, exchange, saveLocal)
	if out != "NETWORK_UNAVAILABLE" {
		t.Fatal(out)
	}
	pending, status := localSession()
	if status != "PAIRED_LOCAL" || pending.Pending == nil || pending.Access != "old" {
		t.Fatal(status)
	}
	never := func(a, b string) (*line.TokenV3IssueResult, error) { t.Fatal("second renewal"); return nil, nil }
	for _, fail := range []string{"PROFILE_MISMATCH", "SESSION_LOGGED_OUT", "REFRESH_REQUIRED"} {
		_, out = authenticate(pending, func(string) string { return fail }, never, func(session) error { t.Fatal("unsafe promotion"); return nil })
		if out == "VERIFIED" {
			t.Fatal(out)
		}
	}
	_, out = authenticate(pending, func(a string) string {
		if a != "new" {
			t.Fatal("wrong candidate")
		}
		return "VERIFIED"
	}, never, saveLocal)
	got, status := localSession()
	if out != "VERIFIED" || status != "PAIRED_LOCAL" || got.Refresh != "rotated" || got.Access != "new" || got.Pending != nil {
		t.Fatal(status, out)
	}
	_, out = authenticate(old, check, exchange, func(session) error { return errors.New("disk") })
	if out != "SAVE_FAILED" {
		t.Fatal(out)
	}
}
func TestSingleRotation(t *testing.T) {
	var wg sync.WaitGroup
	var calls int32
	stored := session{Self: "self", Access: "old", Refresh: "valid"}
	for range 4 {
		wg.Add(1)
		go func() {
			defer wg.Done()
			out := lockedSession(func() string {
				_, result := authenticate(stored, func(a string) string {
					if a == "new" {
						return "VERIFIED"
					}
					return "REFRESH_REQUIRED"
				}, func(_, _ string) (*line.TokenV3IssueResult, error) {
					atomic.AddInt32(&calls, 1)
					time.Sleep(time.Millisecond * 20)
					return &line.TokenV3IssueResult{AccessToken: "new"}, nil
				}, func(s session) error { stored = s; return nil })
				return result
			})
			if out != "VERIFIED" {
				t.Error(out)
			}
		}()
	}
	wg.Wait()
	if calls != 1 {
		t.Fatal("simultaneous rotation")
	}
}
