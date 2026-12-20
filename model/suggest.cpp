// A single request on stdin. Only the caller can display or approve a suggestion.
#include "cactus.h"
#include <cstdio>
#include <vector>
#include <cstring>

static const char tools[] = R"json([
{"type":"function","function":{"name":"search_field","description":"Focus the website search bar, find input or search field to look something up","parameters":{"type":"object","properties":{}}}},
{"type":"function","function":{"name":"reply_box","description":"Focus the chat composer, reply field or message box to start writing","parameters":{"type":"object","properties":{}}}},
{"type":"function","function":{"name":"scroll_up","description":"Move the page upward","parameters":{"type":"object","properties":{}}}},
{"type":"function","function":{"name":"scroll_down","description":"Move the page downward","parameters":{"type":"object","properties":{}}}},
{"type":"function","function":{"name":"none","description":"Ignore unrelated or ambiguous requests","parameters":{"type":"object","properties":{}}}}
])json";

int main() {
    char prompt[161] = {};
    if (!std::fgets(prompt, sizeof prompt, stdin)) return 1;
    prompt[std::strcspn(prompt, "\r\n")] = 0;
    if (!*prompt) return 1;
    auto file = std::fopen("needle3.cact", "rb");
    if (!file) return 1;
    std::vector<unsigned char> weights(35335380);
    const auto n = std::fread(weights.data(), 1, weights.size(), file);
    std::fclose(file);
    cactus_set_threads(2);
    if (n != weights.size() || cactus_load(weights.data(), n) != 0 ||
        cactus_models() != CACTUS_TEXT || cactus_init("", tools, nullptr) < 0) return 1;
    char result[4096] = {};
    if (cactus_complete(prompt, nullptr, 0, 32, result, sizeof result) <= 0) return 1;
    std::puts(result);
}
