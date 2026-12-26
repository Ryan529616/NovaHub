package main

import (
	"crypto/sha256"
	"encoding/hex"
	"errors"
	"os"
	"sort"
	"strings"
	"unicode"
	"unicode/utf8"

	"github.com/beeper/line/pkg/line"
	"golang.org/x/text/unicode/norm"
)

type directoryAPI interface {
	GetAllContactIds() ([]string, error)
	GetContactsV2([]string) (*line.ContactsResponse, error)
}
type peer struct{ Mid, Name, Original string }
type candidate struct {
	Name     string `json:"name"`
	Original string `json:"original,omitempty"`
	Ref      string `json:"ref"`
	Match    string `json:"match"`
	score    int
}

func digest(values ...string) string {
	h := sha256.Sum256([]byte(strings.Join(values, "\x00")))
	return hex.EncodeToString(h[:10])
}
func (p peer) ref(self string) string { return digest(self, p.Mid, p.Name, p.Original) }
func validText(s string, limit int) bool {
	return strings.TrimSpace(s) != "" && s == strings.TrimSpace(s) && utf8.ValidString(s) && utf8.RuneCountInString(s) <= limit && !strings.ContainsFunc(s, func(r rune) bool {
		return unicode.IsControl(r) || r >= 0x202a && r <= 0x202e || r >= 0x2066 && r <= 0x2069 || r == 0x2028 || r == 0x2029
	})
}
func key(s string) string { return strings.ToLower(norm.NFKC.String(strings.TrimSpace(s))) }
func loose(s string) string {
	return strings.Map(func(r rune) rune {
		if r == '珮' {
			return '佩'
		}
		if unicode.IsLetter(r) || unicode.IsNumber(r) {
			return r
		}
		return -1
	}, key(s))
}
func nameScore(query, name string) (int, string) {
	if name == "" {
		return 0, ""
	}
	if query == name {
		return 100, "exact"
	}
	q, n := key(query), key(name)
	if q != "" && q == n {
		return 90, "normalized"
	}
	if q != "" && strings.Contains(n, q) {
		return 80, "partial"
	}
	q, n = loose(q), loose(n)
	if q == "" {
		return 0, ""
	}
	if n == q {
		return 70, "similar"
	}
	if strings.Contains(n, q) {
		return 60, "similar"
	}
	// A few ordered characters, e.g. a surname plus the last character.
	if utf8.RuneCountInString(q) >= 2 {
		rest := n
		for _, r := range q {
			_, after, ok := strings.Cut(rest, string(r))
			if !ok {
				return 0, ""
			}
			rest = after
		}
		return 40, "initials"
	}
	return 0, ""
}
func suggestions(self string, all []peer, query string, alias *peer) []candidate {
	out := []candidate{}
	for _, p := range all {
		score, match := nameScore(query, p.Name)
		if alt, _ := nameScore(query, p.Original); alt > score {
			score = alt
			match = "original"
		}
		if alias != nil && *alias == p {
			score = 110
			match = "confirmed_alias"
		}
		if score == 0 {
			continue
		}
		original := p.Original
		if original == p.Name {
			original = ""
		}
		out = append(out, candidate{p.Name, original, p.ref(self), match, score})
	}
	sort.Slice(out, func(i, j int) bool {
		if out[i].score == out[j].score {
			return out[i].Ref < out[j].Ref
		}
		return out[i].score > out[j].score
	})
	return out[:min(len(out), 5)]
}
func selectPeer(self string, all []peer, query, ref string, alias *peer) (peer, string) {
	var found peer
	if alias != nil && ref == "" {
		for _, p := range all {
			if p == *alias {
				return p, "OK"
			}
		}
		return peer{}, "ALIAS_CHANGED"
	}
	for _, p := range all {
		if ref != "" && p.ref(self) != ref || p.Name != query {
			continue
		}
		if found.Mid != "" {
			return peer{}, "AMBIGUOUS"
		}
		found = p
	}
	if found.Mid == "" {
		return peer{}, "CHOOSE_CONTACT"
	}
	return found, "OK"
}

type binding struct {
	Self, Alias string
	Peer        peer
}

func aliasName(self, q string) string { return "alias-" + digest(self, key(q)) }
func readAlias(self, q string) (*peer, string) {
	var b binding
	err := load(aliasName(self, q), &b)
	if errors.Is(err, os.ErrNotExist) {
		return nil, "OK"
	}
	if err != nil || b.Self != self || key(b.Alias) != key(q) || b.Peer.Mid == "" {
		return nil, "ALIAS_CHANGED"
	}
	return &b.Peer, "OK"
}
func directory(c directoryAPI, self string) ([]peer, bool, string) {
	ids, err := c.GetAllContactIds()
	if err != nil || len(ids) > 20000 {
		return nil, false, "CONTACTS_UNAVAILABLE"
	}
	wanted := make([]string, 0, len(ids))
	seen := map[string]bool{}
	for _, id := range ids {
		if !strings.HasPrefix(id, "u") || id == self || seen[id] {
			continue
		}
		wanted = append(wanted, id)
		seen[id] = true
	}
	var all []peer
	for i := 0; i < len(wanted); i += 50 {
		batch := wanted[i:min(i+50, len(wanted))]
		resp, err := c.GetContactsV2(batch)
		if err != nil || resp == nil {
			return nil, false, "CONTACTS_UNAVAILABLE"
		}
		for _, id := range batch {
			ct, ok := resp.Contacts[id]
			if !ok {
				continue
			}
			item := ct.Contact
			if item.Mid != "" && item.Mid != id {
				return nil, false, "CONTACTS_UNAVAILABLE"
			}
			name := item.EffectiveDisplayName()
			if !validText(name, 100) {
				continue
			}
			orig := item.DisplayName
			if !validText(orig, 100) {
				orig = ""
			}
			all = append(all, peer{id, name, orig})
		}
	}
	return all, len(all) == len(wanted), "OK"
}
