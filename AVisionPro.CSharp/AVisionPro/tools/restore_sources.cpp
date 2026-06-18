#include <fstream>
#include <iostream>
#include <map>
#include <string>
#include <sys/stat.h>

static std::string unescapeJsonString(const std::string &input)
{
    std::string out;
    out.reserve(input.size());
    for (size_t i = 0; i < input.size(); ++i) {
        if (input[i] != '\\') {
            out.push_back(input[i]);
            continue;
        }
        if (i + 1 >= input.size())
            break;
        const char c = input[++i];
        switch (c) {
        case 'n': out.push_back('\n'); break;
        case 'r': out.push_back('\r'); break;
        case 't': out.push_back('\t'); break;
        case '"': out.push_back('"'); break;
        case '\\': out.push_back('\\'); break;
        default: out.push_back(c); break;
        }
    }
    return out;
}

static bool extractJsonStringFrom(const std::string &text, size_t start, const std::string &key, std::string &value, size_t &endPos)
{
    const std::string needle = "\"" + key + "\":\"";
    const size_t pos = text.find(needle, start);
    if (pos == std::string::npos)
        return false;

    size_t i = pos + needle.size();
    std::string raw;
    while (i < text.size()) {
        const char c = text[i++];
        if (c == '\\' && i < text.size()) {
            raw.push_back('\\');
            raw.push_back(text[i++]);
            continue;
        }
        if (c == '"')
            break;
        raw.push_back(c);
    }
    value = unescapeJsonString(raw);
    endPos = i;
    return true;
}

static void mkdirs(const std::string &path)
{
    std::string cur;
    for (size_t i = 0; i < path.size(); ++i) {
        cur.push_back(path[i]);
        if (path[i] == '/' && !cur.empty())
            mkdir(cur.c_str(), 0755);
    }
}

static void processToolBlock(const std::string &line, size_t blockStart, const std::string &base, std::map<std::string, std::string> &files)
{
    std::string name;
    size_t endPos = 0;
    if (!extractJsonStringFrom(line, blockStart, "name", name, endPos))
        return;

    std::string path;
    if (!extractJsonStringFrom(line, blockStart, "path", path, endPos))
        return;
    if (path.rfind(base, 0) != 0)
        return;

    const std::string rel = path.substr(base.size());

    if (name == "Write") {
        std::string contents;
        if (extractJsonStringFrom(line, blockStart, "contents", contents, endPos))
            files[rel] = contents;
    } else if (name == "StrReplace") {
        auto it = files.find(rel);
        if (it == files.end())
            return;
        std::string oldStr, newStr;
        if (!extractJsonStringFrom(line, blockStart, "old_string", oldStr, endPos))
            return;
        if (!extractJsonStringFrom(line, blockStart, "new_string", newStr, endPos))
            return;
        const size_t pos = it->second.find(oldStr);
        if (pos != std::string::npos)
            it->second.replace(pos, oldStr.size(), newStr);
    }
}

int main()
{
    const std::string transcript =
        "/home/YM/.cursor/projects/home-YM-psx/agent-transcripts/"
        "f458091f-e870-40cc-8def-b4e55990c549/f458091f-e870-40cc-8def-b4e55990c549.jsonl";
    const std::string base = "/home/YM/桌面/psx/AVisionPro/";

    std::ifstream in(transcript);
    if (!in) {
        std::cerr << "Cannot open transcript\n";
        return 1;
    }

    std::map<std::string, std::string> files;
    std::string line;
    while (std::getline(in, line)) {
        size_t searchFrom = 0;
        while (true) {
            const size_t pos = line.find("\"type\":\"tool_use\"", searchFrom);
            if (pos == std::string::npos)
                break;
            processToolBlock(line, pos, base, files);
            searchFrom = pos + 10;
        }
    }

    for (const auto &entry : files) {
        const std::string full = base + entry.first;
        mkdirs(full.substr(0, full.find_last_of('/')));
        std::ofstream out(full, std::ios::binary);
        if (!out) {
            std::cerr << "Failed to write " << full << "\n";
            continue;
        }
        out << entry.second;
    }

    std::cout << "Restored " << files.size() << " files\n";
    return 0;
}
