package main

import (
	"bufio"
	"context"
	"encoding/json"
	"github.com/beeper/line/pkg/e2ee"
	"io"
	"os"
	"strings"
)

type request struct {
	Contact, Ref, Text string
	Pages              int
}

func run(ctx context.Context, action string) {
	var q request
	sc := bufio.NewScanner(os.Stdin)
	isGroup := strings.HasPrefix(action, "group-")
	if isGroup {
		action = strings.TrimPrefix(action, "group-")
		if action == "bind" {
			done("INVALID_ACTION")
			return
		}
	}
	switch action {
	case "send", "bind":
		if !console() {
			done("TERMINAL_REQUIRED")
			return
		}
		q.Contact = ask(sc, "LINE 完整名稱或已確認別名（綁定時可輸入片段） > ")
		if action == "send" {
			q.Ref = ask(sc, "候選 ref（群組必填，唯一好友可留空） > ")
		}
	case "read", "find", "preview":
		dec := json.NewDecoder(io.LimitReader(os.Stdin, 16384))
		dec.DisallowUnknownFields()
		if dec.Decode(&q) != nil || dec.Decode(new(any)) != io.EOF {
			done("BAD_QUERY")
			return
		}
	default:
		done("INVALID_ACTION")
		return
	}
	if !validText(q.Contact, 100) || strings.ContainsAny(q.Contact, "*?") || q.Pages < 0 || q.Pages > 6 || q.Ref != "" && len(q.Ref) != 20 ||
		isGroup && action != "find" && q.Ref == "" || action == "find" && (q.Ref != "" || q.Pages != 0) || action != "preview" && q.Text != "" || action == "preview" && !validText(strings.ReplaceAll(q.Text, "\n", " "), 1000) {
		done("BAD_QUERY")
		return
	}
	s, c, status := authorized(ctx)
	if status != "VERIFIED" {
		done(status)
		return
	}
	if isGroup {
		groupCommand(ctx, c, s, q, action, sc)
		return
	}
	alias, status := readAlias(s.Self, q.Contact)
	if status != "OK" {
		done(status)
		return
	}
	all, complete, status := directory(c, s.Self)
	if status != "OK" {
		done(status)
		return
	}
	if action == "find" {
		emit(map[string]any{"status": "OK", "candidates": suggestions(s.Self, all, q.Contact, alias), "partial": !complete})
		return
	}
	if action == "bind" {
		done(bind(sc, s.Self, all, q.Contact))
		return
	}
	if !complete && alias == nil && q.Ref == "" {
		done("NEED_REF")
		return
	}
	p, status := selectPeer(s.Self, all, q.Contact, q.Ref, alias)
	if status != "OK" {
		done(status)
		return
	}
	m, err := e2ee.NewManager()
	if err != nil {
		done("SEALING_UNAVAILABLE")
		return
	}
	defer m.Close()
	if m.LoadMyKeyFromExportedMap(s.Keys) != nil {
		done("SEALING_UNAVAILABLE")
		return
	}
	if action == "read" {
		r := history(ctx, c, m, s.Self, p, max(q.Pages, 1))
		r.VerifiedAlias = alias != nil && *alias == p && q.Ref == ""
		emit(r)
		return
	}
	if action == "send" {
		q.Text = promptMessage(sc)
	}
	msg, status := prepare(c, m, s.Self, p, q.Text)
	if status != "OK" {
		done(status)
		return
	}
	if action == "preview" {
		emit(map[string]any{"status": "PREVIEW_ONLY", "name": p.Name, "ref": p.ref(s.Self), "encrypted": true, "sent": false})
		return
	}
	if action == "send" {
		done(interactiveSend(ctx, c, s, p, q.Text, msg, sc))
		return
	}
	done("INVALID_ACTION")
}
