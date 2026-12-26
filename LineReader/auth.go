package main

import (
	"context"
	"errors"
	"net"
	"runtime"
	"time"

	"github.com/beeper/line/pkg/line"
	"golang.org/x/sys/windows"
)

// Return bounded diagnostic codes only; endpoint messages may contain private data.
func profileStatus(err error, profile *line.Profile, expected string) string {
	switch {
	case err == nil:
		if profile == nil || profile.Mid == "" {
			return "PROFILE_UNAVAILABLE"
		}
		if expected == "" || profile.Mid != expected {
			return "PROFILE_MISMATCH"
		}
		return "VERIFIED"
	case line.IsRefreshRequired(err):
		return "REFRESH_REQUIRED"
	case line.IsLoggedOut(err):
		return "SESSION_LOGGED_OUT"
	case line.IsUnauthorizedStatus(err):
		return "SESSION_UNAUTHORIZED"
	case line.HTTPStatusCode(err) == 429:
		return "RATE_LIMITED"
	}
	var network net.Error
	if errors.As(err, &network) || errors.Is(err, context.DeadlineExceeded) {
		return "NETWORK_UNAVAILABLE"
	}
	if line.HTTPStatusCode(err) >= 500 {
		return "SERVICE_UNAVAILABLE"
	}
	if line.IsTalkException(err) {
		return "PROFILE_REJECTED"
	}
	return "PROFILE_UNAVAILABLE"
}

// The GUI and independent CLI requests share a DPAPI session. Serialize only
// login commits and authentication, never browser/QR waits or message operations.
func lockedSession(fn func() string) string {
	runtime.LockOSThread()
	defer runtime.UnlockOSThread()
	name, _ := windows.UTF16PtrFromString("Local\\Relay.LINE.Session.v1")
	h, err := windows.CreateMutex(nil, false, name)
	if err != nil && !errors.Is(err, windows.ERROR_ALREADY_EXISTS) {
		return "AUTH_BUSY"
	}
	defer windows.CloseHandle(h)
	state, err := windows.WaitForSingleObject(h, 15000)
	if err != nil || (state != windows.WAIT_OBJECT_0 && state != windows.WAIT_ABANDONED) {
		return "AUTH_BUSY"
	}
	defer windows.ReleaseMutex(h)
	return fn()
}

type renewal struct {
	Access  string
	Refresh string
}

type profileCheck func(string) string
type exchange func(string, string) (*line.TokenV3IssueResult, error)

// A response can rotate both tokens. Checkpoint it under DPAPI so a network
// interruption cannot lose the next refresh token. A checkpoint cannot be
// used for any operation until the expected account has been verified.
func authenticate(s session, check profileCheck, refresh exchange, commit func(session) error) (session, string) {
	if s.Pending == nil {
		status := check(s.Access)
		if status != "REFRESH_REQUIRED" {
			return s, status
		}
		if s.Refresh == "" {
			return s, "REPAIR_LOGIN"
		}
		result, err := refresh(s.Access, s.Refresh)
		if err != nil {
			status = profileStatus(err, nil, s.Self)
			if status == "PROFILE_UNAVAILABLE" || status == "REFRESH_REQUIRED" {
				status = "REFRESH_FAILED"
			}
			return s, status
		}
		if result == nil || result.AccessToken == "" {
			return s, "REFRESH_FAILED"
		}
		next := renewal{result.AccessToken, result.RefreshToken}
		if next.Refresh == "" {
			next.Refresh = s.Refresh
		}
		s.Pending = &next
		if commit(s) != nil {
			return s, "SAVE_FAILED"
		}
	}
	if s.Pending.Access == "" || s.Pending.Refresh == "" {
		return s, "SESSION_INVALID"
	}
	status := check(s.Pending.Access)
	if status == "REFRESH_REQUIRED" {
		return s, "REPAIR_LOGIN"
	}
	if status != "VERIFIED" {
		return s, status
	}
	s.Access, s.Refresh, s.Pending = s.Pending.Access, s.Pending.Refresh, nil
	if commit(s) != nil {
		return s, "SAVE_FAILED"
	}
	return s, "VERIFIED"
}

func authorized(ctx context.Context) (session, *line.Client, string) {
	var active session
	var client *line.Client
	state := lockedSession(func() string {
		current, status := localSession()
		if status != "PAIRED_LOCAL" {
			return status
		}
		check := func(access string) string {
			client = line.NewClient(access)
			sub, cancel := context.WithTimeout(ctx, 15*time.Second)
			defer cancel()
			profile, err := client.GetProfileContext(sub)
			return profileStatus(err, profile, current.Self)
		}
		active, status = authenticate(current, check, func(access, refresh string) (*line.TokenV3IssueResult, error) {
			return line.NewClient(access).RefreshAccessToken(refresh)
		}, func(updated session) error { return save("session", updated) })
		return status
	})
	if state != "VERIFIED" {
		return session{}, nil, state
	}
	return active, client, state
}

func verifyProfile(ctx context.Context) {
	s, _, status := authorized(ctx)
	emit(map[string]any{"status": status, "renewable": status == "VERIFIED" && s.Refresh != ""})
}
