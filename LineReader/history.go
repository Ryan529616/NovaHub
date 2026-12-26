package main

import (
	"context"
	"encoding/json"
	"github.com/beeper/line/pkg/e2ee"
	"github.com/beeper/line/pkg/line"
	"sort"
	"strings"
)

type historyAPI interface {
	GetRecentMessagesV2(string, int) ([]*line.Message, error)
	GetPreviousMessagesV2WithRequest(context.Context, string, line.MessageIDWrapper, int) ([]*line.Message, error)
	GetE2EEPublicKey(string, int, int) (*line.E2EEPublicKey, error)
}
type row struct {
	Who, Text           string
	At                  int64
	Author              string
	MentionsMe, IsReply bool
	member              string
}
type result struct {
	Status, Name, Ref             string
	VerifiedAlias                 bool
	Rows                          []row
	Examined, Unreadable, NonText int
	Interrupted                   bool
}

func decrypt(c historyAPI, m *e2ee.Manager, msg *line.Message, peerID string, outgoing bool, attempted map[int]bool) string {
	n := len(msg.Chunks)
	if n == 0 {
		if msg.ContentMetadata["e2eeVersion"] != "" {
			return ""
		}
		return msg.Text
	}
	if n < 5 || m == nil {
		return ""
	}
	index := n - 2
	if outgoing {
		index++
	}
	raw, err := e2ee.DecodeKeyID(msg.Chunks[index])
	if err != nil || raw == 0 {
		return ""
	}
	if !m.HasMemberPublicKey(peerID, raw) {
		if attempted[raw] || len(attempted) >= 12 {
			return ""
		}
		attempted[raw] = true
		pk, err := c.GetE2EEPublicKey(peerID, 1, raw)
		if err != nil || pk == nil || pk.PublicKey == "" {
			return ""
		}
		kid, err := pk.KeyID.Int64()
		if err != nil || int(kid) != raw {
			return ""
		}
		m.RegisterPeerPublicKey(peerID, raw, pk.PublicKey)
	}
	plain, err := m.DecryptMessageV2(msg, outgoing)
	if err != nil {
		return ""
	}
	var body struct{ Text string }
	if strings.HasPrefix(plain, "{") {
		if json.Unmarshal([]byte(plain), &body) != nil {
			return ""
		}
		return body.Text
	}
	return plain
}
func history(ctx context.Context, c historyAPI, m *e2ee.Manager, self string, p peer, pages int) result {
	return readHistory(ctx, c, m, self, p, pages, nil)
}
func readHistory(ctx context.Context, c historyAPI, m *e2ee.Manager, self string, p peer, pages int, group *groupKeys) result {
	r := result{Status: "OK", Name: p.Name, Ref: p.ref(self), Rows: []row{}}
	attempted := map[int]bool{}
	seen := map[string]bool{}
	var end line.MessageIDWrapper
	for page := 0; page < pages; page++ {
		var batch []*line.Message
		var err error
		if page == 0 {
			batch, err = c.GetRecentMessagesV2(p.Mid, 50)
		} else {
			batch, err = c.GetPreviousMessagesV2WithRequest(ctx, p.Mid, end, 50)
		}
		if err != nil {
			if page == 0 {
				return result{Status: "READ_FAILED"}
			}
			r.Interrupted = true
			break
		}
		before := len(seen)
		for _, msg := range batch {
			if msg == nil {
				return result{Status: "WRONG_THREAD"}
			}
			if group != nil {
				if group.room != p.Mid || group.self != self || msg.ToType != 2 || msg.To != p.Mid || !strings.HasPrefix(msg.From, "u") {
					return result{Status: "WRONG_THREAD"}
				}
			} else if msg.ToType != 0 || !((msg.From == self && msg.To == p.Mid) || (msg.From == p.Mid && msg.To == self)) {
				return result{Status: "WRONG_THREAD"}
			}
			if msg.ID == "" || seen[msg.ID] {
				continue
			}
			seen[msg.ID] = true
			r.Examined++
			end = line.MessageIDWrapper{MessageID: msg.ID, DeliveredTime: msg.DeliveredTime}
			if end.DeliveredTime == "" {
				end.DeliveredTime = msg.CreatedTime
			}
			if msg.ContentType != 0 {
				r.NonText++
				continue
			}
			at, e := msg.CreatedTime.Int64()
			outgoing := msg.From == self
			who := "other"
			if outgoing {
				who = "me"
			}
			var body string
			if group != nil {
				body = group.body(msg)
			} else {
				body = decrypt(c, m, msg, p.Mid, outgoing, attempted)
			}
			if e != nil || at <= 0 || strings.TrimSpace(body) == "" {
				r.Unreadable++
				continue
			}
			item := row{Who: who, Text: body, At: at}
			if group != nil {
				if !outgoing {
					item.member = msg.From
				}
				item.MentionsMe = mentions(msg, self)
				item.IsReply = msg.RelatedMessageID != ""
			}
			r.Rows = append(r.Rows, item)
		}
		if len(batch) < 50 || len(seen) == before {
			break
		}
	}
	// The service returns the most recent item first, even on equal timestamps.
	for a, b := 0, len(r.Rows)-1; a < b; a, b = a+1, b-1 {
		r.Rows[a], r.Rows[b] = r.Rows[b], r.Rows[a]
	}
	sort.SliceStable(r.Rows, func(i, j int) bool { return r.Rows[i].At < r.Rows[j].At })
	return r
}
