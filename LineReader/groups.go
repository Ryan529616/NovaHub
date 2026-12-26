package main

import (
	"bufio"
	"context"
	"encoding/json"
	"github.com/beeper/line/pkg/e2ee"
	"github.com/beeper/line/pkg/line"
	"sort"
	"strconv"
	"strings"
	"time"
)

type groupDirectoryAPI interface {
	GetAllChatMids(bool, bool) (*line.GetAllChatMidsResponse, error)
	GetChats([]string, bool, bool) (*line.GetChatsResponse, error)
}
type groupKeyAPI interface {
	GetLastE2EEGroupSharedKey(string) (*line.E2EEGroupSharedKey, error)
	GetE2EEGroupSharedKey(string, int) (*line.E2EEGroupSharedKey, error)
	GetE2EEPublicKey(string, int, int) (*line.E2EEPublicKey, error)
}

func groups(c groupDirectoryAPI) ([]peer, string) {
	ids, err := c.GetAllChatMids(true, false)
	if err != nil || ids == nil || len(ids.MemberChatMids) > 5000 {
		return nil, "GROUP_LIST_FAILED"
	}
	set := map[string]bool{}
	var wanted []string
	for _, id := range ids.MemberChatMids {
		if strings.HasPrefix(id, "c") && !set[id] {
			set[id] = true
			wanted = append(wanted, id)
		}
	}
	var rooms []peer
	for start := 0; start < len(wanted); start += 20 {
		batch := wanted[start:min(start+20, len(wanted))]
		resp, e := c.GetChats(batch, false, false)
		if e != nil || resp == nil {
			return nil, "GROUP_LIST_FAILED"
		}
		batchIDs := map[string]bool{}
		for _, id := range batch {
			batchIDs[id] = true
		}
		for _, chat := range resp.Chats {
			if !batchIDs[chat.ChatMid] || chat.Type != 0 {
				return nil, "GROUP_LIST_FAILED"
			}
			delete(batchIDs, chat.ChatMid)
			if validText(chat.ChatName, 100) {
				rooms = append(rooms, peer{Mid: chat.ChatMid, Name: chat.ChatName})
			}
		}
	}
	return rooms, "OK"
}
func groupSnapshot(c groupDirectoryAPI, self string, p peer) (string, int) {
	r, e := c.GetChats([]string{p.Mid}, true, false)
	if e != nil || r == nil || len(r.Chats) != 1 {
		return "", 0
	}
	x := r.Chats[0]
	if x.Type != 0 || x.ChatMid != p.Mid || x.ChatName != p.Name || x.Extra.GroupExtra == nil {
		return "", 0
	}
	var roster []string
	for id := range x.Extra.GroupExtra.MemberMids {
		if !strings.HasPrefix(id, "u") {
			return "", 0
		}
		roster = append(roster, id)
	}
	if len(roster) == 0 {
		return "", 0
	}
	sort.Strings(roster)
	return digest(p.ref(self), strings.Join(roster, ",")), len(roster)
}

type groupKeys struct {
	api        groupKeyAPI
	m          *e2ee.Manager
	self, room string
	tried      map[string]bool
}

func (k *groupKeys) member(mid string, id int) bool {
	if !strings.HasPrefix(mid, "u") || id == 0 {
		return false
	}
	if k.m.HasMemberPublicKey(mid, id) {
		return true
	}
	key := mid + ":" + strconv.Itoa(id)
	if k.tried[key] || len(k.tried) >= 64 {
		return false
	}
	k.tried[key] = true
	pk, e := k.api.GetE2EEPublicKey(mid, 1, id)
	if e != nil || pk == nil {
		return false
	}
	n, e := pk.KeyID.Int64()
	if e != nil || int(n) != id {
		return false
	}
	k.m.RegisterPeerPublicKey(mid, id, pk.PublicKey)
	return k.m.HasMemberPublicKey(mid, id)
}

// Use existing Letter Sealing membership only. Never register a key, join,
// retry with plaintext or write to account settings.
func (k *groupKeys) ready(id int) bool {
	if id != 0 && k.m.HasGroupKey(k.room, id) {
		return true
	}
	var key *line.E2EEGroupSharedKey
	var err error
	if id == 0 {
		key, err = k.api.GetLastE2EEGroupSharedKey(k.room)
	} else {
		tag := "g:" + strconv.Itoa(id)
		if k.tried[tag] || len(k.tried) >= 64 {
			return false
		}
		k.tried[tag] = true
		key, err = k.api.GetE2EEGroupSharedKey(k.room, id)
	}
	if err != nil || key == nil || key.GroupKeyID == 0 || (id != 0 && key.GroupKeyID != id) || (key.Receiver != "" && key.Receiver != k.self) || !k.member(key.Creator, key.CreatorKeyID) {
		return false
	}
	_, err = k.m.UnwrapGroupSharedKey(k.room, key)
	return err == nil && k.m.HasGroupKey(k.room, key.GroupKeyID)
}
func (k *groupKeys) body(x *line.Message) string {
	n := len(x.Chunks)
	if n == 0 {
		if x.ContentMetadata["e2eeVersion"] != "" {
			return ""
		}
		return x.Text
	}
	if n < 5 {
		return ""
	}
	from, e1 := e2ee.DecodeKeyID(x.Chunks[n-2])
	group, e2 := e2ee.DecodeKeyID(x.Chunks[n-1])
	if e1 != nil || e2 != nil || group == 0 || !k.ready(group) || x.From != k.self && !k.member(x.From, from) {
		return ""
	}
	plain, _, err := k.m.DecryptGroupMessage(x, k.room, x.From == k.self)
	if err != nil {
		return ""
	}
	var payload struct{ Text string }
	if strings.HasPrefix(plain, "{") {
		if json.Unmarshal([]byte(plain), &payload) != nil {
			return ""
		}
		return payload.Text
	}
	return plain
}
func (k *groupKeys) seal(text string) (*line.Message, string) {
	if !validText(strings.ReplaceAll(text, "\n", " "), 1000) || !strings.HasPrefix(k.room, "c") {
		return nil, "INVALID_TEXT"
	}
	if !k.ready(0) {
		return nil, "SEALING_UNAVAILABLE"
	}
	chunks, e := k.m.EncryptGroupMessage(k.room, k.self, text)
	if e != nil || len(chunks) < 5 {
		return nil, "SEALING_UNAVAILABLE"
	}
	now := strconv.FormatInt(time.Now().UnixMilli(), 10)
	return &line.Message{ID: "local-" + now, From: k.self, To: k.room, ToType: 2, CreatedTime: json.Number(now), Chunks: chunks, ContentMetadata: map[string]string{"e2eeVersion": strconv.Itoa(e2ee.ChunksVersion(chunks))}}, "OK"
}
func mentions(x *line.Message, self string) bool {
	var data struct{ Mentionees []struct{ M string } }
	if json.Unmarshal([]byte(x.ContentMetadata["MENTION"]), &data) == nil {
		for _, m := range data.Mentionees {
			if m.M == self {
				return true
			}
		}
	}
	return false
}
func authorLabels(c directoryAPI, self string, p peer, r *result) {
	unique := map[string]bool{}
	ids := []string{}
	for _, row := range r.Rows {
		if row.member != "" && !unique[row.member] {
			ids = append(ids, row.member)
			unique[row.member] = true
		}
	}
	labels := map[string]string{}
	for i := 0; i < len(ids); i += 50 {
		batch := ids[i:min(i+50, len(ids))]
		contacts, err := c.GetContactsV2(batch)
		if err != nil || contacts == nil {
			break
		}
		for _, id := range batch {
			profile := contacts.Contacts[id].Contact
			if profile.Mid != "" && profile.Mid != id {
				continue
			}
			if name := profile.EffectiveDisplayName(); validText(name, 100) {
				labels[id] = name
			}
		}
	}
	for i := range r.Rows {
		item := &r.Rows[i]
		if item.member == "" {
			continue
		}
		label := labels[item.member]
		if label == "" {
			label = "成員"
		}
		item.Author = label + " · " + digest(self, p.Mid, item.member)[:8]
		item.member = ""
	}
}
func headID(c historyAPI, p peer) string {
	a, e := c.GetRecentMessagesV2(p.Mid, 1)
	if e != nil || len(a) != 1 || a[0] == nil || a[0].To != p.Mid || a[0].ToType != 2 {
		return ""
	}
	return a[0].ID
}
func groupCommand(ctx context.Context, c *line.Client, s session, q request, action string, sc *bufio.Scanner) {
	list, status := groups(c)
	if status != "OK" {
		done(status)
		return
	}
	if action == "find" {
		emit(map[string]any{"status": "OK", "candidates": suggestions(s.Self, list, q.Contact, nil), "partial": true})
		return
	}
	p, status := selectPeer(s.Self, list, q.Contact, q.Ref, nil)
	if status != "OK" {
		done(status)
		return
	}
	roster, size := groupSnapshot(c, s.Self, p)
	if roster == "" {
		done("GROUP_CHANGED")
		return
	}
	m, e := e2ee.NewManager()
	if e != nil {
		done("SEALING_UNAVAILABLE")
		return
	}
	defer m.Close()
	if m.LoadMyKeyFromExportedMap(s.Keys) != nil {
		done("SEALING_UNAVAILABLE")
		return
	}
	keys := &groupKeys{c, m, s.Self, p.Mid, map[string]bool{}}
	if action == "read" {
		r := readHistory(ctx, c, m, s.Self, p, max(1, q.Pages), keys)
		if r.Status == "OK" {
			authorLabels(c, s.Self, p, &r)
		}
		if after, _ := groupSnapshot(c, s.Self, p); after != roster {
			done("GROUP_CHANGED")
			return
		}
		emit(r)
		return
	}
	if action != "preview" && action != "send" {
		done("INVALID_ACTION")
		return
	}
	if action == "send" {
		q.Text = promptMessage(sc)
	}
	msg, status := keys.seal(q.Text)
	if status != "OK" {
		done(status)
		return
	}
	preview := map[string]any{"name": p.Name, "ref": q.Ref, "kind": "group", "members": size, "encrypted": true, "account": digest(s.Self)}
	if action == "preview" {
		preview["sent"] = false
		preview["status"] = "PREVIEW_ONLY"
		emit(preview)
		return
	}
	head := headID(c, p)
	if head == "" {
		done("CHANGED")
		return
	}
	preview["message"] = q.Text
	ok := confirm(sc, preview, "傳送到整個 LINE 群組")
	done(sendSealed(c, msg, 2, ok, func() bool {
		v, state := localSession()
		if state != "PAIRED_LOCAL" || s.Self != v.Self || s.Access != v.Access {
			return false
		}
		profile, e := c.GetProfileContext(ctx)
		if e != nil || profile == nil || profile.Mid != s.Self {
			return false
		}
		again, _ := groupSnapshot(c, s.Self, p)
		return again == roster && headID(c, p) == head && ctx.Err() == nil
	}))
}
