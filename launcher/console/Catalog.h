#pragma once

#include <cstring>
#include <string>
#include <vector>

// The game parser owns all symbols. Keep only copied, game-encoded strings
// across frames and discard the index when a load starts.
namespace catalog {
struct Item {
    std::string code, name;
};

inline std::vector<Item> items;
inline int cursor = 0, count = 0, itemClass = -1, nameField = -1;

inline void reset() {
    items.clear();
    cursor = count = 0;
    itemClass = nameField = -1;
}

inline bool ready() { return count > 0 && cursor == count; }

inline bool isItem(zCPar_Symbol* sym) {
    // Non-constant instances include local variables and function arguments.
    if (!sym || sym->type != zPAR_TYPE_INSTANCE || !(sym->flags & zPAR_FLAG_CONST)) return false;
    auto* parent = sym->parent;
    for (int n = 0; n < 16 && parent && parent->type == zPAR_TYPE_PROTOTYPE; ++n)
        parent = parent->parent;
    return parent && parent == parser->symtab.table.parray[itemClass];
}

inline int operand(const unsigned char* p) {
    int value;
    std::memcpy(&value, p, sizeof(value));
    return value;
}

inline std::string staticName(zCPar_Symbol* sym) {
    // Recognize only the initializer prefix [CALL prototype] PUSHVAR literal,
    // PUSHVAR C_ITEM.NAME, ASSIGNSTR. Never run constructors or scan into the
    // next function looking for a match. Computed names remain code-only.
    const auto& buf = parser->stack;
    if (!buf.stack || nameField < 0 || buf.stacksize < 11) return {};
    int pos = -1;
    sym->GetStackPos(pos, 0);
    if (pos < 0 || pos > buf.stacksize - 11) return {};
    const unsigned char* p = buf.stack + pos;
    if (*p == zPAR_TOK_CALL && sym->parent->type == zPAR_TYPE_PROTOTYPE) {
        if (pos > buf.stacksize - 16) return {};
        p += 5;
    }
    if (p[0] != zPAR_TOK_PUSHVAR || p[5] != zPAR_TOK_PUSHVAR ||
        operand(p + 6) != nameField || p[10] != zPAR_TOK_ASSIGNSTR) return {};
    const int id = operand(p + 1);
    if (id < 0 || id >= count) return {};
    auto* literal = parser->symtab.table.parray[id];
    if (!literal || literal->type != zPAR_TYPE_STRING || literal->ele != 1 ||
        !(literal->flags & zPAR_FLAG_CONST) || (literal->flags & zPAR_FLAG_CLASSVAR) ||
        !literal->stringdata) return {};
    const auto& text = *literal->stringdata;
    if (text.Length() <= 0 || text.Length() > 255 || !text.ToChar()) return {};
    return std::string(text.ToChar(), text.Length());
}

inline void step() {
    if (!parser) return;
    const auto& table = parser->symtab.table;
    if (count != table.numInArray) reset();
    if (ready() || !table.parray || table.numInArray <= 0 || table.numInArray > table.numAlloc) return;
    if (!count) {
        itemClass = parser->GetIndex(zSTRING("C_ITEM"));
        if (itemClass < 0 || itemClass >= table.numInArray) return;
        nameField = parser->GetIndex(zSTRING("C_ITEM.NAME"));
        count = table.numInArray;
        items.reserve(4096);
    }

    // Bound both the cheap table walk and the more expensive string copies.
    int scanned = 0, added = 0;
    while (cursor < count && scanned++ < 8192 && added < 128) {
        auto* sym = table.parray[cursor++];
        if (!isItem(sym) || sym->name.Length() <= 0 || sym->name.Length() > 127 ||
            !sym->name.ToChar()) continue;
        std::string code(sym->name.ToChar(), sym->name.Length());
        if (code.find_first_not_of("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789_")
            != std::string::npos) continue;
        items.push_back({code, staticName(sym)});
        ++added;
    }
}
}
