"""Read current staff jobs from validated contract records (FM26 26.3.2).

The saved job is not staff r4, a department-list index, or an attribute estimate.
See docs/StaffJobs.md for the native serializer and category evidence.
"""
import struct
from bisect import bisect_right
from save_compatibility import edition

# Native job codes; the low bit adds the player/employee dual role.
# Keep the family label where the native category is known but the detailed
# current title has not been established. In particular do not import obsolete
# names (e.g. 22 = Media Pundit, 48 = Youth Coach) from old FM enum tables.
JOBS = {
    2: ('coach', False),
    10: ('director_of_football', False),
    12: ('physio', False),
    14: ('scout', False),
    16: ('manager', False),
    20: ('assistant_manager', False),
    22: ('set_piece_coach', False),
    26: ('fitness_coach', False),
    34: ('goalkeeping_coach', False),
    38: ('doctor', True),
    40: ('head_sports_science', False),
    44: ('chief_scout', False),
    46: ('doctor', True),
    48: ('sports_scientist', False),
    50: ('head_physio', False),
    58: ('analyst', True),
    60: ('analyst', True),
    62: ('analyst', True),
    64: ('head_youth_development', False),
    86: ('head_player_development', False),
    88: ('technical_director', False),
}


def job_preferences(raw, tag, end):
    """Five independently matched saved 'Roles' fields, not Genie percentages.

    The variable list between contract ownership and the role vector must be
    bounded, followed by its zero word, marker 1, fifteen 1..20 bytes and a
    structurally valid trailer. No searching for a convenient run of bytes.
    Other slots remain unnamed pending discriminating profile samples.
    """
    if tag < 0 or tag + 35 > min(end, len(raw)):
        return {}
    count = raw[tag + 29]
    if count > 64:
        return {}
    at = tag + 35 + count * 9
    if at + 28 > min(end, len(raw)) or raw[at-5:at] != b'\0\0\0\0\1':
        return {}
    ratings = raw[at:at+15]
    if not all(1 <= value <= 20 for value in ratings) or raw[at+15:at+19] != bytes(4):
        return {}
    day, year = struct.unpack_from('<HH', raw, at+19)
    if not (0 <= day <= 366 and 1900 <= year <= 2200 and raw[at+23] in (0, 1)
            and raw[at+24:at+28] == bytes.fromhex('01006c07')):
        return {}
    return dict(zip(('manager', 'assistant_manager', 'coach', 'physio', 'scout'), ratings[:5]))


def job_fields(code):
    if type(code) is not int or not 0 <= code <= 255:
        return {}
    known = JOBS.get(code & 0xFE)
    if known is None:
        return {}  # Unknown is not unemployed.
    return dict(jobCode=code, jobKey=known[0], jobFamilyOnly=known[1],
                isPlayerJob=bool(code & 1))


def fm27_job_fields(code):
    """FM27 titles supported by the public job record and supplied staff screens."""
    fields = job_fields(code)
    if type(code) is not int or not 0 <= code <= 255:
        return {}
    base = code & 254
    if base in (4, 6):
        return dict(jobCode=code, jobKey='chairperson' if base == 4 else 'director',
                    jobFamilyOnly=False, isPlayerJob=bool(code & 1))
    if base in (38, 60, 62) and fields:
        fields['jobFamilyOnly'] = False
    titles = {2: 'fm27_coach', 34: 'fm27_goalkeeping_coach', 38: 'fm27_club_doctor',
              40: 'fm27_head_sports_science', 60: 'fm27_performance_analyst', 62: 'head_performance_analyst'}
    if base in titles and fields:
        fields['jobTitleKey'] = titles[base]
    return fields


def preferred_jobs(ratings):
    """Use fmsave's named fields; keep zero distinct from a missing rating."""
    if ratings is None:
        return {}
    fields = ('manager', 'assistant_manager', 'coach', 'fitness_coach', 'goalkeeping_coach',
              'set_piece_coach', 'physio', 'sports_scientist', 'director_of_football',
              'technical_director', 'head_of_youth_development', 'scout', 'loan_manager',
              'chief_data_analyst')
    keys = {'head_of_youth_development': 'head_youth_development',
            'chief_data_analyst': 'head_performance_analyst'}
    return {keys.get(field, field): value for field in fields
            if type(value := getattr(ratings, field, None)) is int and 0 <= value <= 20}


def additional_staff_jobs(person, job):
    ratings = {**job.get('jobPreferences', {}), **preferred_jobs(getattr(person, 'job_ratings', None))}
    extra = getattr(person, 'secondary_job', None)
    if extra is None:
        return dict(job, jobPreferences=ratings)
    code = extra.raw
    secondary = fm27_job_fields(code)
    key = secondary.get('jobTitleKey') or secondary.get('jobKey')
    if code & 254 == 86:
        key = 'loan_manager'
    return dict(job, jobPreferences=ratings, secondaryJobKey=key, secondaryJobCode=code)


class StaffJobReader:
    def __init__(self, store):
        from fmsave.readers.staff import find_staff_layouts
        from fmsave.readers.contracts import build_contract_decoder
        self.store = store
        self.fm27 = edition(store.save.info) == "FM27"
        self.clock = store.save.info.game_date
        layouts = find_staff_layouts(store.save.info.section_schemas, store.save.info.build)
        self.layout = layouts.staff
        contract = layouts.contracts
        # The native basic-contract writer places Cjob immediately after wage.
        if (contract.tag, contract.selector_offset, contract.team_id_offset,
                contract.wage_offset) != (bytes.fromhex('01006c07'), 5, 9, 17):
            raise ValueError('Unsupported staff job contract layout')
        self.decoder = build_contract_decoder(contract, store.save._context.club_index(),
                                              store.save.info.game_date, str(store.path))

    def read(self, person, header):
        from fmsave._errors import CorruptSaveError
        if self.fm27:
            # FM27 also stores current club roles without paid contract terms.
            # Do not require an ability block to expose its independently decoded role.
            if person.is_human_manager:
                return {}
            code = getattr(getattr(person, 'job', None), 'raw', None)
            fields = fm27_job_fields(code)
            if fields and header is not None and person.has_contract:
                try:
                    preferences = self._read(person, header).get('jobPreferences')
                    if preferences:
                        fields['jobPreferences'] = preferences
                except (CorruptSaveError, ValueError, IndexError, struct.error):
                    pass
            return fields
        if header is None:
            return {}
        if person.is_human_manager or not person.has_contract or person.team_id is None:
            return {}
        if (person.contract_start is not None and person.contract_start > self.clock
                or person.contract_end is not None and person.contract_end < self.clock):
            return {}
        try:
            return self._read(person, header)
        except (CorruptSaveError, ValueError, IndexError, struct.error):
            return {}  # An unavailable job must not remove the rest of the profile.

    def _read(self, person, header):
        from fmsave.readers.staff import _staff_unknown, locate_contracted_header
        from fmsave.readers.contracts import (
            CHAIN_RECORD_TEAM_ID, CHAIN_RECORD_WAGE, CHAIN_RECORD_START,
            CHAIN_RECORD_END, CHAIN_RECORD_HAS_TERMS,
        )
        raw = self.store.raw
        if header < 0 or header + 14 > len(raw):
            return {}
        person_id = struct.unpack_from('<I', raw, header)[0]
        # Staff person-index and UID are different identifiers. Bound the search
        # by the next indexed player and by the upstream ownership-search cap.
        records = self.store.records
        position = bisect_right(records.pindexes, person_id)
        end = min(len(raw), header + self.layout.contract_header_search_bytes)
        if position < len(records.record_offsets):
            end = min(end, records.record_offsets[position] + records.layout.pindex_offset)
        if end <= header:
            return {}
        found = self.decoder._find_chain_records(raw, header, end, True, person_id)
        if found is None:
            return {}
        matches = []
        for tag, record in zip(*found):
            if (tag < header or tag + 24 > end
                    or struct.unpack_from('<I', raw, tag + 5)[0] != person_id + 1):
                continue
            # Join to exactly the contract fmsave chose for this club row,
            # including the date and signature. Never choose the first record
            # or take a national-team/old/future contract belonging to this ID.
            if (record[CHAIN_RECORD_TEAM_ID] != person.team_id
                    or record[CHAIN_RECORD_WAGE] != person.wage
                    or record[CHAIN_RECORD_START] != person.contract_start
                    or record[CHAIN_RECORD_END] != person.contract_end
                    or not record[CHAIN_RECORD_HAS_TERMS]):
                continue
            signature = _staff_unknown(None, record)
            if any(person.unknown.get(key) != value for key, value in signature.items()):
                continue
            if locate_contracted_header(raw, person_id, tag, self.layout) != header:
                continue
            matches.append((raw[tag + 21], tag))
        if len(matches) != 1:
            return {}
        code, tag = matches[0]
        fields = job_fields(code)
        preferences = job_preferences(raw, tag, end)
        if preferences:
            fields['jobPreferences'] = preferences
        return fields
